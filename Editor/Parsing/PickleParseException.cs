using System;

namespace HamerSoft.Pickle.Editor.Parsing
{
    /// <summary>
    /// Thrown by <see cref="GherkinDocumentLoader"/> when the vendored Gherkin parser
    /// fails to parse a `.feature` file. Carries the file path and the parser's own
    /// message so a caller can report exactly which file and why.
    /// </summary>
    public sealed class PickleParseException : Exception
    {
        public string FilePath { get; }
        public string ParserMessage { get; }

        public PickleParseException(string filePath, string parserMessage)
            : base($"Failed to parse Gherkin feature file '{filePath}': {parserMessage}")
        {
            FilePath = filePath;
            ParserMessage = parserMessage;
        }
    }
}
