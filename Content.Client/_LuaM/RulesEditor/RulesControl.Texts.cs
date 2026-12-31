using Content.Client._Technovoid.RulesEditor;

namespace Content.Client.Info;

public sealed partial class RulesControl
{
    private RulesTextUIController Texts => UserInterfaceManager.GetUIController<RulesTextUIController>();

    protected override void EnteredTree()
    {
        base.EnteredTree();
        Texts.OnChanged += Reload;
    }

    protected override void ExitedTree()
    {
        base.ExitedTree();
        Texts.OnChanged -= Reload;
    }

    private void Reload()
    {
        if (_currentEntry != null && Texts.CanOpen(_currentEntry))
            SetGuide(_currentEntry, false);
        else
            SetGuide(null, false);
    }
}
