# Step definitions

## Cucumber Expressions vs. raw regex

A `[Given]`/`[When]`/`[Then]` pattern is classified automatically:

1. If it contains a real Cucumber Expression placeholder (`{name}`, not an escaped `\{`), it is
   **always** a Cucumber Expression - even if it also starts with `^` or ends with `$` as literal
   text.
2. Otherwise, if it starts with `^` or ends with `$` (the Cucumber/Reqnroll raw-regex convention),
   it's a **raw regex**.
3. Otherwise, if it contains regex-only syntax (`\d \D \w \W \s \S`, wildcards `.* .+ .?`, or
   `(?...)` group constructs), it's a **raw regex**.
4. Otherwise - including plain literal text with no placeholders at all - it's a **Cucumber
   Expression**.

A raw regex is auto-anchored (`^...$`) if it isn't already, so it always matches the whole step
text, the same way a Cucumber Expression does.

`[Given]`/`[When]`/`[Then]` all allow multiple attributes on one method, so a single step method
can have several pattern aliases.

## Custom parameter types

Register a custom Cucumber Expression parameter type one of two ways:

- **Attribute**, discovered by the same assembly scan that finds step methods - a static method,
  exactly one `string` parameter, non-`void` return:

  ```csharp
  [ParameterType("swatch", @"red|green|blue")]
  public static Color ParseSwatch(string raw) => raw == "red" ? Color.red : Color.green;
  ```

- **Direct call**, e.g. from `[InitializeOnLoadMethod]` (must run before the first scenario,
  since patterns compile lazily on first read):

  ```csharp
  ParameterTypes.Register<Color>("swatch", @"red|green|blue", raw => ParseSwatch(raw));
  ```

  (Pick a name that isn't already a built-in - see `references/parameter-types.md`'s Reserved
  names section. Pickle already ships `{color}` for hex colors; `swatch` here is just an example
  of registering your own distinct parameter type.)

Registering a built-in name (any of the ones in `references/parameter-types.md`) throws/logs a
conflict; re-registering the exact same `(name, pattern, converter)` is an idempotent no-op. A
custom type is excluded from Pickle's missing-step snippet generator, and only one pattern is
supported per custom type name.

## Data tables and doc strings

A step's data table can be converted manually:

```csharp
public List<T> ToList<T>(this PickleDataTable table) where T : new();   // header row + N rows
public T ToObject<T>(this PickleDataTable table) where T : new();       // two-column key/value table
```

Column/key-to-property matching is case/underscore/space-insensitive, or pin it explicitly with
`[TableColumn("name")]` on the property. Per-cell conversion reuses any custom `[ParameterType]`/
`ParameterTypes.Register<T>` converter in scope before falling back to `Convert.ChangeType`.

Or skip the manual call entirely - a step method can declare a typed trailing parameter instead
of `PickleDataTable`, and it's bound automatically:

```csharp
[Given("the quest log contains:")]
public void GivenTheQuestLogContains(List<InventoryItem> items) { ... }   // auto List<T> binding

[Given("the settings are:")]
public void GivenTheSettingsAre(QuestSettings settings) { ... }           // auto plain-class binding
```

A closed `List<T>` always auto-binds; a plain class or struct auto-binds if it's non-abstract with
a usable parameterless constructor or at least one settable public property. A bare primitive or
enum isn't eligible either way, automatic or manual: `ToObject<T>`/`ToList<T>` match table
keys/headers to *properties* on `T`, and a primitive or enum has no properties - there's nothing
for Pickle to bind onto it.

A doc string binds to a plain `string` trailing parameter by default. Declare a `PickleDocString`
instead to also get its media type (the `json` in a fenced doc string opened with ```json):

```csharp
[Given("the payload is:")]
public void GivenThePayloadIs(PickleDocString doc) { /* doc.Content, doc.MediaType */ }
```
