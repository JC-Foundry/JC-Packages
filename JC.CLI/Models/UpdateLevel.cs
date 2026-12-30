namespace JC.CLI.Models;

/// <summary>How far an update without a version may go.</summary>
public enum UpdateLevel
{
    /// <summary>The newest version within the current major.</summary>
    Minor,

    /// <summary>The newest patch within the current minor.</summary>
    Patch,

    /// <summary>The newest version of all.</summary>
    Major
}
