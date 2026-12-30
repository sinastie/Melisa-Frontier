using Robust.Shared.Network;

namespace Content.Server._LuaM.Administration.RoleAccess;

public sealed record PlayerSummary(NetUserId Id, string Name, DateTime First, DateTime Seen, TimeSpan Played);
