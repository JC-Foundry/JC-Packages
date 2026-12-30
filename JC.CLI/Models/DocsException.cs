namespace JC.CLI.Models;

/// <summary>An expected failure whose message is shown to the user as it is.</summary>
public class DocsException(string message) : Exception(message);
