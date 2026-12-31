namespace Content.Shared._LuaM.Stacks;

[ByRefEvent]
public record struct StackUserSplitEvent(EntityUid User, int Amount, bool Handled = false);
