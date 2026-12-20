using Content.Server.Access.Components;
using Content.Server.Access.Systems;
using Content.Server.Administration;
using Content.Shared.Access.Components;
using Content.Shared.Administration;
using Robust.Shared.Toolshed;

namespace Content.Server.Access;

[ToolshedCommand, AdminCommand(AdminFlags.Mapping)]
public sealed class AddAccessLogCommand : ToolshedCommand
{
    [CommandImplementation]
    public void AddAccessLog(IInvocationContext ctx, EntityUid input, float seconds, string accessor)
    {
        EnsureComp<AccessReaderComponent>(input);
        var log = EnsureComp<AccessReaderLogComponent>(input);

        var accessLogCount = log.AccessLog.Count;
        if (accessLogCount >= log.AccessLogLimit)
            ctx.WriteLine($"WARNING: Surpassing the limit of the log by {accessLogCount - log.AccessLogLimit+1} entries!");

        var accessTime = TimeSpan.FromSeconds(seconds);
        EntityManager.System<AccessReaderLogSystem>().LogAccess(input, accessor, accessTime, true);
        ctx.WriteLine($"Successfully added access log to {input} with this information inside:\n " +
                      $"Time of access: {accessTime}\n " +
                      $"Accessed by: {accessor}");
    }

    [CommandImplementation]
    public void AddAccessLogPiped(IInvocationContext ctx, [PipedArgument] EntityUid input, float seconds, string accessor)
    {
        AddAccessLog(ctx, input, seconds, accessor);
    }
}
