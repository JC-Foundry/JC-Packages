namespace JC.CLI.Models;

public enum FileState
{
    Current,

    /// <summary>Not generated yet, or deleted since.</summary>
    Missing,

    /// <summary>Unchanged since the last sync, but the restored packages now give different content.</summary>
    Outdated,

    /// <summary>Changed by something other than this tool.</summary>
    Edited,

    /// <summary>Generated earlier and no longer needed.</summary>
    Obsolete,

    /// <summary>In the way of a generated file, and not owned by this tool.</summary>
    Conflict
}
