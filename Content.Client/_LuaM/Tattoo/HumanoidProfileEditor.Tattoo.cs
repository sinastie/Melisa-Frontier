using Content.Client._Technovoid.Tattoo;
using Content.Client._Technovoid.Tattoo.Studio;
using Content.Client._LuaM.UserInterface.Hud;
using Content.Client.Stylesheets;
using Content.Shared._Technovoid.Tattoo;

namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    private TattooWindow? _tattoo;

    private void InitTattoo()
    {
        SetHudClass(LobbyHudStyles.Button, TattooOpen);
        TattooOpen.OnPressed += _ => AskTattoo();
        Note(Loc.GetString("tattoo-note"), HudPalette.TextDim);
    }

    private void AskTattoo()
    {
        if (_tattoo != null)
        {
            _tattoo.MoveToFront();
            return;
        }
        _entManager.System<TattooSystem>().Ask(answer =>
        {
            if (!VisibleInTree || _tattoo != null)
                return;
            if (answer.Refusal == TattooRefusal.None)
                OpenTattoo();
            else
                Note(Refused(answer), HudPalette.Caution);
        });
    }

    private void OpenTattoo()
    {
        if (Profile == null)
            return;
        var doll = new TattooDoll(Profile);
        if (doll.Read() is not { } mask)
        {
            doll.Dispose();
            Note(Loc.GetString("tattoo-refused-body"), HudPalette.Caution);
            return;
        }
        Note(Loc.GetString("tattoo-note"), HudPalette.TextDim);
        _tattoo = new TattooWindow(doll, mask, Profile.Appearance.Tattoo);
        _tattoo.OnSaved += SaveTattoo;
        _tattoo.OnClose += () => _tattoo = null;
        _tattoo.OpenCentered();
    }

    private void SaveTattoo(string ink)
    {
        if (Profile == null || ink == Profile.Appearance.Tattoo)
            return;
        Profile = Profile.WithCharacterAppearance(Profile.Appearance.WithTattoo(ink));
        ReloadPreview();
        UpdateSaveButton();
        Note(Loc.GetString("tattoo-saved"), HudPalette.Good);
    }

    private void CloseTattoo()
    {
        _tattoo?.Close();
    }

    private void Note(string text, Color color)
    {
        TattooNote.SetMessage(text, color);
    }

    private static string Refused(TattooAnswerEvent answer) => answer.Refusal switch
    {
        TattooRefusal.Off => Loc.GetString("tattoo-refused-off"),
        TattooRefusal.Green => Loc.GetString("tattoo-refused-green", ("hours", answer.Hours)),
        _ when answer.Until is { } until => Loc.GetString("tattoo-refused-until", ("date", until.ToLocalTime().ToString("dd.MM.yyyy HH:mm"))),
        _ => Loc.GetString("tattoo-refused-forever"),
    };
}
