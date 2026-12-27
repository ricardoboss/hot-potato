namespace HotPotato.Compiler.Semantics;

// A source error aborts the current function; other declarations can still be checked.
internal sealed class LoweringException : Exception;
