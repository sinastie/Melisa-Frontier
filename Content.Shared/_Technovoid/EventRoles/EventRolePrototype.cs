using Content.Shared.Administration;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Shared._Technovoid.EventRoles;

[Prototype]
public sealed partial class EventRolePrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [DataField(required: true)]
    public ProtoId<JobPrototype> Job;

    [DataField(required: true)]
    public List<AdminFlags> Flags = new();

    [DataField]
    public int Order;
}
