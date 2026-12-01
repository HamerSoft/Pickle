using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HamerSoft.Pickle.Editor.Execution;
using HamerSoft.Pickle.Editor.Parsing;
using Unity.CodeEditor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Process = System.Diagnostics.Process;

namespace HamerSoft.Pickle.Editor.Tooling.FeatureBrowser
{
    /// <summary>
    /// Editor window that browses every <c>.feature</c> file in the project in a folder tree, previewing the
    /// selected file's Gherkin source with keyword highlighting, and refreshing itself when feature files change
    /// on disk.
    /// </summary>
    internal sealed class FeatureFileBrowserWindow : EditorWindow
    {
        private const float TreePaneWidth = 250f;

        /// <summary>
        /// Finds every <c>.feature</c> file in the project. Defaults to <see cref="FeatureFileDiscovery.FindFeatureFiles"/>;
        /// overridable in tests.
        /// </summary>
        internal Func<IReadOnlyList<string>> DiscoverFeatureFiles = FeatureFileDiscovery.FindFeatureFiles;

        /// <summary>
        /// Resolves a project-relative asset path (<c>"Assets/..."</c>/<c>"Packages/..."</c>) to an absolute
        /// filesystem path for reading. Defaults to resolving against the project root; overridable in tests.
        /// </summary>
        internal Func<string, string> ResolveAbsolutePath = ResolveAgainstProjectRoot;

        /// <summary>
        /// Whether Neovim is available to launch. Defaults to <see cref="NvimSupport.IsAvailable"/>;
        /// overridable in tests. Evaluated once in <see cref="CreateGUI"/> and cached — never re-checked per repaint.
        /// </summary>
        internal Func<bool> CheckNvimAvailable = NvimSupport.IsAvailable;

        /// <summary>
        /// Starts an OS process. Defaults to a real <see cref="Process.Start(string, string)"/> wrapped in a
        /// try/catch that logs a warning on failure; overridable in tests.
        /// </summary>
        internal Action<string, string> StartProcess = DefaultStartProcess;

        internal const string TagFilterSettingsKey = "Pickle.TagFilterExpression";

        /// <summary>Reads the persisted tag filter expression. Defaults to <see cref="EditorUserSettings"/>; overridable in tests.</summary>
        internal Func<string> ReadPersistedExpression = () => EditorUserSettings.GetConfigValue(TagFilterSettingsKey);

        /// <summary>Persists the raw tag filter text (valid or not). Defaults to <see cref="EditorUserSettings"/>; overridable in tests.</summary>
        internal Action<string> PersistExpression = value => EditorUserSettings.SetConfigValue(TagFilterSettingsKey, value);

        /// <summary>Applies a validated expression to the real static filter. Defaults to <see cref="PickleTagFilter.Expression"/>; overridable in tests.</summary>
        internal Action<string> SetFilterExpression = value => PickleTagFilter.Expression = value;

        private bool _nvimAvailableCached;

        internal FeatureFileTreeNode SelectedNode { get; private set; }

        internal TreeView TreeViewElement { get; private set; }

        internal ScrollView PreviewScrollView { get; private set; }

        internal Button EditButton { get; private set; }

        internal Button RevealButton { get; private set; }

        internal Button NvimButton { get; private set; }

        internal IReadOnlyList<TreeViewItemData<FeatureFileTreeNode>> CurrentTreeRoots { get; private set; } =
            Array.Empty<TreeViewItemData<FeatureFileTreeNode>>();

        internal IReadOnlyDictionary<string, PickleFeature> ParsedFeatureCache { get; private set; } =
            new Dictionary<string, PickleFeature>();

        internal TwoPaneSplitView SplitView { get; private set; }

        internal TextField TagFilterField { get; private set; }

        internal Label TagFilterErrorLabel { get; private set; }

        [MenuItem("Tools/HamerSoft/Pickle/Feature File Browser")]
        private static void Open()
        {
            GetWindow<FeatureFileBrowserWindow>("Feature File Browser");
        }

        private void OnEnable()
        {
            FeatureFileChangeWatcher.FeatureFilesChanged += RefreshTree;
        }

        private void OnDisable()
        {
            FeatureFileChangeWatcher.FeatureFilesChanged -= RefreshTree;
        }

        internal void CreateGUI()
        {
            TagFilterField = new TextField("Tag filter:")
            {
                tooltip = "Changes take effect next time the Test Runner refreshes its test list."
            };
            TagFilterErrorLabel = new Label { style = { display = DisplayStyle.None } };
            TagFilterField.RegisterValueChangedCallback(evt => ApplyTagFilterExpression(evt.newValue));
            var filterRow = new VisualElement();
            filterRow.Add(TagFilterField);
            filterRow.Add(TagFilterErrorLabel);
            // Insert, not Add: this must render above splitView regardless of when in this
            // method splitView itself gets added to rootVisualElement.
            rootVisualElement.Insert(0, filterRow);

            var persistedExpression = ReadPersistedExpression();
            TagFilterField.SetValueWithoutNotify(persistedExpression ?? string.Empty);

            var featureFilePaths = DiscoverFeatureFiles();
            CurrentTreeRoots = FeatureFileTree.Build(featureFilePaths);
            ParsedFeatureCache = FeatureParseCache.Build(featureFilePaths, ResolveAbsolutePath);
            FeatureFileTree.ApplyExclusionFlags(CurrentTreeRoots, ParsedFeatureCache);

            var splitView = new TwoPaneSplitView(0, TreePaneWidth, TwoPaneSplitViewOrientation.Horizontal);
            // TwoPaneSplitView has no implicit height: its non-fixed pane grows to fill the split
            // view's OWN space, but the split view itself defaults to flexGrow 0, so rootVisualElement's
            // default column layout collapses it to its content's minimum height (just tall enough for
            // the header's buttons) instead of filling the window. flexGrow 1 makes it fill the window.
            splitView.style.flexGrow = 1;
            SplitView = splitView;
            rootVisualElement.Add(splitView);

            TreeViewElement = new TreeView
            {
                makeItem = () => new Label(),
                bindItem = (element, index) =>
                {
                    var node = TreeViewElement.GetItemDataForIndex<FeatureFileTreeNode>(index);
                    var label = (Label)element;
                    label.text = node.Name;
                    label.style.opacity = node.FullyExcluded ? 0.5f : 1f;
                },
            };
            // TreeView.SetRootItems needs IList<T>; FeatureFileTree.Build only promises IReadOnlyList<T>, so
            // materialize a list rather than casting and coupling to its concrete return type.
            TreeViewElement.SetRootItems(CurrentTreeRoots.ToList());
            TreeViewElement.selectionChanged += selectedItems =>
            {
                FeatureFileTreeNode selected = null;
                foreach (var item in selectedItems)
                {
                    selected = item as FeatureFileTreeNode;
                    break;
                }

                OnFeatureFileSelected(selected);
            };
            TreeViewElement.Rebuild();
            // TreeView resets its own flex-basis to 0 (overriding whatever TwoPaneSplitView assigns a
            // fixed pane), which collapses it to zero width if added to the split view directly. Adding
            // it inside a plain wrapper, and letting the TreeView fill that wrapper instead, keeps the
            // split view's own fixed-pane sizing mechanism untouched by the TreeView's internal styling.
            TreeViewElement.style.flexGrow = 1;
            var treePane = new VisualElement();
            treePane.Add(TreeViewElement);
            splitView.Add(treePane);

            var rightPane = new VisualElement();
            var previewHeader = new VisualElement { name = "preview-header" };
            previewHeader.style.flexDirection = FlexDirection.Row;
            BuildActionButtons(previewHeader);
            PreviewScrollView = new ScrollView();
            rightPane.Add(previewHeader);
            rightPane.Add(PreviewScrollView);
            splitView.Add(rightPane);

            // Evaluated once and cached here, never re-checked per repaint or per selection change.
            _nvimAvailableCached = CheckNvimAvailable();
            // Nothing is selected yet, so NvimButton starts disabled, consistent with Edit/Reveal.
            NvimButton.SetEnabled(false);

            if (!string.IsNullOrWhiteSpace(persistedExpression))
            {
                ApplyTagFilterExpression(persistedExpression);
            }
        }

        /// <summary>
        /// Validates <paramref name="rawValue"/> before ever touching <see cref="PickleTagFilter.Expression"/> -
        /// that setter only stores the string, it never parses (parsing is lazy, inside the internal
        /// <see cref="PickleTagFilter.Matches"/>), so assigning before validating would let an invalid
        /// expression become the active filter silently. An empty/whitespace value clears the filter
        /// (<c>null</c>) rather than being parsed - <see cref="TagExpression.Parse"/> throws on an empty string,
        /// but <see cref="PickleTagFilter.Matches"/> already treats a <c>null</c>/empty expression as
        /// "always match", so parsing one here would wrongly flag clearing the field as an error.
        /// </summary>
        internal void ApplyTagFilterExpression(string rawValue)
        {
            PersistExpression(rawValue);

            if (string.IsNullOrWhiteSpace(rawValue))
            {
                SetFilterExpression(null);
                TagFilterErrorLabel.style.display = DisplayStyle.None;
            }
            else
            {
                try
                {
                    TagExpression.Parse(rawValue);
                    SetFilterExpression(rawValue);
                    TagFilterErrorLabel.style.display = DisplayStyle.None;
                }
                catch (PickleTagExpressionException e)
                {
                    TagFilterErrorLabel.text = e.Message;
                    TagFilterErrorLabel.style.display = DisplayStyle.Flex;
                }
            }

            FeatureFileTree.ApplyExclusionFlags(CurrentTreeRoots, ParsedFeatureCache);
            TreeViewElement.Rebuild();

            OnFeatureFileSelected(SelectedNode);
        }

        private void BuildActionButtons(VisualElement previewHeader)
        {
            EditButton = new Button(OnEditButtonClicked) { text = "Edit" };
            RevealButton = new Button(OnRevealButtonClicked) { text = "Show in Explorer" };
            NvimButton = new Button(OnNvimButtonClicked) { name = "nvim-button", tooltip = "Open in Neovim" };
            NvimButton.style.width = 24;
            NvimButton.style.height = 24;
            NvimButton.style.unityBackgroundScaleMode = ScaleMode.ScaleToFit;
            var nvimIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(
                "Packages/com.hamersoft.pickle/Editor/Tooling/FeatureBrowser/Icons/neovim-logo.png");
            if (nvimIcon != null)
            {
                NvimButton.style.backgroundImage = new StyleBackground(nvimIcon);
            }

            EditButton.SetEnabled(false);
            RevealButton.SetEnabled(false);
            NvimButton.SetEnabled(false);

            previewHeader.Add(EditButton);
            previewHeader.Add(RevealButton);
            previewHeader.Add(NvimButton);
        }

        internal void RefreshTree()
        {
            if (TreeViewElement == null)
            {
                // Defends against a theoretical pre-CreateGUI call (e.g. the change-watcher event firing
                // before the window has finished constructing its UI).
                return;
            }

            var previouslySelectedPath = SelectedNode?.AssetPath;

            var featureFilePaths = DiscoverFeatureFiles();
            CurrentTreeRoots = FeatureFileTree.Build(featureFilePaths);
            ParsedFeatureCache = FeatureParseCache.Build(featureFilePaths, ResolveAbsolutePath);
            FeatureFileTree.ApplyExclusionFlags(CurrentTreeRoots, ParsedFeatureCache);
            TreeViewElement.SetRootItems(CurrentTreeRoots.ToList());
            TreeViewElement.Rebuild(); // RefreshTree needs an explicit Rebuild since it's called outside CreateGUI's initial build.

            if (previouslySelectedPath != null &&
                TryFindNodeByAssetPath(CurrentTreeRoots, previouslySelectedPath, out var found))
            {
                TreeViewElement.SetSelectionById(found.id);
                OnFeatureFileSelected(found.data);
            }
            else
            {
                TreeViewElement.ClearSelection();
                OnFeatureFileSelected(null);
            }
        }

        /// <summary>
        /// Recursively searches <paramref name="items"/> for a leaf (file) node whose <see cref="FeatureFileTreeNode.AssetPath"/>
        /// equals <paramref name="assetPath"/>, so a refresh can re-select the same file by path even though
        /// tree-view ids may have shifted.
        /// </summary>
        private static bool TryFindNodeByAssetPath(IReadOnlyList<TreeViewItemData<FeatureFileTreeNode>> items,
            string assetPath, out TreeViewItemData<FeatureFileTreeNode> found)
        {
            foreach (var item in items)
            {
                if (item.data.IsFile && item.data.AssetPath == assetPath)
                {
                    found = item;
                    return true;
                }

                if (item.children != null && TryFindNodeByAssetPath(item.children.ToList(), assetPath, out found))
                {
                    return true;
                }
            }

            found = default;
            return false;
        }

        internal void OnFeatureFileSelected(FeatureFileTreeNode node)
        {
            SelectedNode = node;
            PreviewScrollView.Clear();

            var isFileSelected = node != null && node.IsFile;
            EditButton.SetEnabled(isFileSelected);
            RevealButton.SetEnabled(isFileSelected);
            NvimButton.SetEnabled(isFileSelected && _nvimAvailableCached);

            if (node == null || !node.IsFile)
            {
                return;
            }

            var absolutePath = ResolveAbsolutePath(node.AssetPath);
            if (!File.Exists(absolutePath))
            {
                // Stale selection: the file was deleted on disk since the last refresh. Leave the preview
                // empty rather than throwing; the tree will catch up on the next change-watcher refresh.
                return;
            }

            var text = File.ReadAllText(absolutePath);
            // Normalize CRLF to LF first so a CRLF-saved file doesn't leave a trailing '\r' on every line,
            // and so the single-trailing-newline trim below strips exactly one blank line either way.
            text = text.Replace("\r\n", "\n");
            // Strip at most one trailing newline (as most editors save) so it doesn't produce a spurious
            // blank final line in the preview; further trailing blank lines in the file are real content
            // and must stay, so this is deliberately not TrimEnd('\n').
            if (text.EndsWith("\n", StringComparison.Ordinal))
            {
                text = text.Substring(0, text.Length - 1);
            }

            var lines = text.Split('\n');

            IReadOnlyList<ScenarioLineAnnotation> annotations = null;
            if (!string.IsNullOrEmpty(PickleTagFilter.Expression))
            {
                try
                {
                    var feature = GherkinDocumentLoader.Load(absolutePath);
                    annotations = ScenarioFilterAnnotator.Annotate(lines, feature);
                }
                catch (PickleParseException)
                {
                    annotations = null;
                }
            }

            for (var i = 0; i < lines.Length; i++)
            {
                var label = new Label(GherkinLineRenderer.ToRichText(lines[i])) { enableRichText = true };
                var annotation = annotations != null && i < annotations.Count ? annotations[i] : default;
                // Always assigned explicitly (both branches): an inline style never assigned reads back as the
                // struct's default 0f in this detached-panel preview, not the USS-resolved 1f, so leaving the
                // "not excluded" branch unset would make every unannotated/no-filter line look excluded too.
                label.style.opacity = annotation.Excluded ? 0.5f : 1f;
                if (annotation.Suffix != null)
                {
                    label.text += $" <color=#808080>{annotation.Suffix}</color>";
                }
                PreviewScrollView.Add(label);
            }
        }

        /// <summary>
        /// Resolves a project-relative asset path to an absolute filesystem path. <see cref="Path.GetFullPath(string)"/>
        /// resolves a relative path against the current working directory, which for an Editor process is the
        /// project root, so this correctly handles both an embedded package physically under the project's
        /// <c>Packages/</c> folder AND a registry/git/<c>file:</c> package, whose virtual <c>Packages/&lt;name&gt;/...</c>
        /// asset path does not live under the project root on disk at all. <c>Path.Combine(projectRoot, assetPath)</c>
        /// only ever worked for the embedded case and silently produced a non-existent path otherwise.
        /// </summary>
        private static string ResolveAgainstProjectRoot(string assetPath)
        {
            return Path.GetFullPath(assetPath);
        }

        /// <summary>
        /// Resolves <see cref="SelectedNode"/>'s absolute path, guarding against no selection having been
        /// made yet and against a stale selection (the file was deleted on disk since the last refresh).
        /// Returns null and logs a warning in either case.
        /// </summary>
        private string ResolveSelectedFileOrWarn()
        {
            if (SelectedNode == null || !SelectedNode.IsFile)
            {
                Debug.LogWarning("Pickle Feature File Browser: no feature file is selected.");
                return null;
            }

            var absolutePath = ResolveAbsolutePath(SelectedNode.AssetPath);
            if (!File.Exists(absolutePath))
            {
                Debug.LogWarning($"Pickle Feature File Browser: '{absolutePath}' no longer exists on disk.");
                return null;
            }

            return absolutePath;
        }

        private void OnEditButtonClicked()
        {
            var absolutePath = ResolveSelectedFileOrWarn();
            if (absolutePath == null)
            {
                return;
            }

            if (!CodeEditor.CurrentEditor.OpenProject(absolutePath))
            {
                // Most code editor integrations (VS/VS Code/Rider) return false without opening anything
                // when the file extension isn't in their "additional extensions" allow-list, and
                // ".feature" isn't one by default.
                Debug.LogWarning(
                    "Pickle Feature File Browser: the configured code editor declined to open this file. " +
                    "Add 'feature' to Project Settings > Editor > \"Additional extensions to include\" to fix this. " +
                    "Falling back to the OS default application.");
                EditorUtility.OpenWithDefaultApp(absolutePath);
            }
        }

        private void OnRevealButtonClicked()
        {
            var absolutePath = ResolveSelectedFileOrWarn();
            if (absolutePath == null)
            {
                return;
            }

            EditorUtility.RevealInFinder(absolutePath);
        }

        private void OnNvimButtonClicked()
        {
            var absolutePath = ResolveSelectedFileOrWarn();
            if (absolutePath == null)
            {
                return;
            }

            string fileName, arguments;
            switch (Application.platform)
            {
                case RuntimePlatform.WindowsEditor:
                    (fileName, arguments) = NvimSupport.BuildWindowsLaunchCommand(absolutePath);
                    break;
                case RuntimePlatform.OSXEditor:
                    (fileName, arguments) = NvimSupport.BuildMacLaunchCommand(absolutePath);
                    break;
                default:
                    var pathDirectories = Environment.GetEnvironmentVariable("PATH")?.Split(Path.PathSeparator) ??
                                           Array.Empty<string>();
                    (fileName, arguments) = NvimSupport.BuildLinuxLaunchCommand(
                        bin => NvimSupport.IsOnPath(pathDirectories, File.Exists, bin, isWindows: false),
                        absolutePath);
                    break;
            }

            if (fileName == null)
            {
                Debug.LogWarning("Pickle Feature File Browser: no supported terminal emulator was found to launch Neovim.");
                return;
            }

            StartProcess(fileName, arguments);
        }

        private static void DefaultStartProcess(string fileName, string arguments)
        {
            try
            {
                Process.Start(fileName, arguments);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Pickle Feature File Browser: failed to launch '{fileName}': {exception.Message}");
            }
        }
    }
}
