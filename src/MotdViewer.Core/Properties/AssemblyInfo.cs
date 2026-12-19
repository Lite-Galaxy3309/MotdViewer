using System.Runtime.CompilerServices;

// Protocol parsers are internal but must be unit-testable (and are useful to
// anyone reusing the library from a sibling assembly).
[assembly: InternalsVisibleTo("MotdViewer.Core.Tests")]
