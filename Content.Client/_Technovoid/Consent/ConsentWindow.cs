using System.Numerics;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._Technovoid.Consent;

public sealed class ConsentWindow : DefaultWindow
{
    public ConsentWindow(int age)
    {
        Title = Loc.GetString("technovoid-consent-title");
        SetWidth = 440;
        MinSize = new Vector2(440, 200);

        var picker = new ConsentPicker { Margin = new Thickness(8) };
        picker.SetAge(age);
        Contents.AddChild(picker);
    }
}
