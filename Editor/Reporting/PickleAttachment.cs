namespace HamerSoft.Pickle.Editor.Reporting
{
    /// <summary>A record of an attachment that has already been written to disk.</summary>
    public readonly struct PickleAttachment
    {
        public PickleAttachment(string name, string mediaType, string path)
        {
            Name = name;
            MediaType = mediaType;
            Path = path;
        }

        /// <summary>The attachment's name as supplied by the step or scenario that produced it.</summary>
        public string Name { get; }

        /// <summary>The attachment's media type, e.g. "image/png".</summary>
        public string MediaType { get; }

        /// <summary>The absolute path the attachment was written to.</summary>
        public string Path { get; }
    }
}
