using System.Linq;
using Content.Server.Administration;
using Content.Shared._Technovoid.Diseases;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Server._Technovoid.Diseases;

[AdminCommand(AdminFlags.Fun)]
public sealed partial class StrainCommand : LocalizedEntityCommands
{
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private StrainSystem _strains = default!;

    private static readonly string[] Actions = ["list", "seed", "freeze", "clear", "stop"];

    public override string Command => "strain";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length == 0 || !Actions.Contains(args[0]))
        {
            shell.WriteError(Loc.GetString("cmd-strain-help"));
            return;
        }

        if (args[0] == "list")
        {
            var found = _strains.All().ToList();
            if (found.Count == 0)
                shell.WriteLine(Loc.GetString("cmd-strain-none"));

            foreach (var (uid, colony) in found)
                shell.WriteLine(Loc.GetString("cmd-strain-line", ("grid", EntityManager.ToPrettyString(uid).ToString()), ("strain", colony.Strain.LocalizedName), ("cells", colony.Cells.Count), ("cap", colony.Cap), ("by", colony.By)));

            return;
        }

        if (shell.Player?.AttachedEntity is not { } player || EntityManager.GetComponent<TransformComponent>(player).GridUid is not { } ship)
        {
            shell.WriteError(Loc.GetString("cmd-strain-no-grid"));
            return;
        }

        switch (args[0])
        {
            case "seed":
                if (args.Length < 2 || !_prototypes.HasIndex<TechnovoidStrainPrototype>(args[1]))
                {
                    shell.WriteError(Loc.GetString("cmd-strain-help"));
                    return;
                }

                var refusal = _strains.TrySeed(ship, args[1], null, true, shell.Player.Name);
                shell.WriteLine(Loc.GetString(refusal ?? "cmd-strain-seeded"));
                return;
            case "freeze":
                shell.WriteLine(Loc.GetString(_strains.Freeze(ship) ? "cmd-strain-frozen" : "cmd-strain-thawed"));
                return;
            case "clear":
                shell.WriteLine(Loc.GetString(_strains.Clear(ship) ? "cmd-strain-cleared" : "cmd-strain-clean"));
                return;
            case "stop":
                shell.WriteLine(Loc.GetString(_strains.Wither(ship) ? "cmd-strain-stopped" : "cmd-strain-clean"));
                return;
        }
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        return args.Length switch
        {
            1 => CompletionResult.FromOptions(Actions),
            2 when args[0] == "seed" => CompletionResult.FromOptions(CompletionHelper.PrototypeIDs<TechnovoidStrainPrototype>()),
            _ => CompletionResult.Empty,
        };
    }
}
