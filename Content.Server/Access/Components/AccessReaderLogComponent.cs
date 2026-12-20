using Content.Server.Access.Systems;
using Content.Shared.Access.Components;

namespace Content.Server.Access.Components;

/// <summary>
/// Stores <see cref="AccessReaderComponent"/>'s access logs.
/// </summary>
[RegisterComponent, Access(typeof(AccessReaderLogSystem))]
public sealed partial class AccessReaderLogComponent : Component
{
    /// <summary>
    /// A list of past authentications.
    /// </summary>
    [DataField]
    public Queue<AccessRecord> AccessLog = new();

    /// <summary>
    /// A limit on the max size of <see cref="AccessLog"/>
    /// </summary>
    [DataField]
    public int AccessLogLimit = 20;

    /// <summary>
    /// If true logging on successful access uses will be disabled.
    /// Can be set by LOG wire.
    /// </summary>
    [DataField]
    public bool LoggingDisabled;
}

[DataDefinition]
public readonly partial record struct AccessRecord(
    [property: DataField, ViewVariables(VVAccess.ReadWrite)]
    TimeSpan AccessTime,
    [property: DataField, ViewVariables(VVAccess.ReadWrite)]
    string Accessor)
{
    public AccessRecord() : this(TimeSpan.Zero, string.Empty)
    {
    }
}
