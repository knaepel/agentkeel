namespace AgentKeel.Core.Catalog;

/// <summary>Why a catalog server does or does not reach an agent's user-level file.</summary>
public enum ServerAssignment
{
    /// <summary>The agent gets the server.</summary>
    Gets,

    /// <summary>The agent is a further client that is not synced on this machine.</summary>
    AgentNotSynced,

    /// <summary>The server's targets exclude the agent.</summary>
    Excluded,

    /// <summary>The server's targets name other agents only.</summary>
    NotIncluded,

    /// <summary>The agent cannot express this kind of server.</summary>
    Unsupported,

    /// <summary>The server's group goes to the projects in its folder, not to the user file.</summary>
    ProjectsOnly,

    /// <summary>The server's group goes to projects only, and this machine has no folder for it.</summary>
    NoGroupFolder,
}
