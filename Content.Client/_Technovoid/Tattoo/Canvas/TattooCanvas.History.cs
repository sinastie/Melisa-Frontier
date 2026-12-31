using Content.Shared._Technovoid.Tattoo;

namespace Content.Client._Technovoid.Tattoo.Canvas;

public sealed partial class TattooCanvas
{
    private const int Depth = 40;

    private readonly List<(TattooSheet Sheet, List<TattooPiece> Pieces)> _undo = new();
    private readonly List<(TattooSheet Sheet, List<TattooPiece> Pieces)> _redo = new();

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;

    public void Undo()
    {
        if (Busy && !Working)
        {
            Drop();
            Back();
            return;
        }
        if (Finish())
            Swap(_undo, _redo);
    }

    public void Redo()
    {
        if (!Busy && !Painting && _grip == null)
            Swap(_redo, _undo);
    }

    private void Keep()
    {
        _undo.Add((Sheet.Copy(), _pieces));
        if (_undo.Count > Depth)
            _undo.RemoveAt(0);
        _redo.Clear();
        Revision++;
    }

    private void Forget()
    {
        _undo.RemoveAt(_undo.Count - 1);
        Revision++;
    }

    private void Back()
    {
        Restore(_undo[^1]);
        Forget();
    }

    private bool Settle()
    {
        Revision++;
        if (Points <= _limits.Cells && TattooCode.Write(Sheet).Length * 3 / 4 <= _limits.Bytes)
            return true;
        Back();
        Say(Loc.GetString("tattoo-say-full"));
        return false;
    }

    private void Swap(List<(TattooSheet Sheet, List<TattooPiece> Pieces)> from, List<(TattooSheet Sheet, List<TattooPiece> Pieces)> to)
    {
        if (from.Count == 0)
            return;
        to.Add((Sheet, _pieces));
        Restore(from[^1]);
        from.RemoveAt(from.Count - 1);
        Noise(TattooNoise.Click);
    }

    private void Restore((TattooSheet Sheet, List<TattooPiece> Pieces) moment)
    {
        Sheet = moment.Sheet;
        _pieces = moment.Pieces;
        Pick = null;
        Hover = null;
        Changed.UnionWith(TattooBody.Layers);
        Fresh.Clear();
        Revision++;
    }
}
