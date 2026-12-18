using Content.Shared._LuaM.RpPanel;

namespace Content.Client._LuaM.RpPanel;

public sealed class RpPhraseEditorSystem : EntitySystem
{
    public event Action<Dictionary<string, List<RpPhrase>>>? StateReceived;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<RpPhraseStateEvent>(ev => StateReceived?.Invoke(ev.Phrases));
    }

    public void RequestState()
    {
        RaiseNetworkEvent(new RpPhraseRequestEvent());
    }

    public void Save(string dataset, List<RpPhrase>? phrases)
    {
        RaiseNetworkEvent(new RpPhraseSaveEvent(dataset, phrases));
    }
}
