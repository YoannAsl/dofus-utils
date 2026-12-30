using AtelierDofus.Core.Harebourg;

namespace AtelierDofus.App.Views;

public sealed class HarebourgFloor : GameLayer
{
    private readonly HarebourgMarks marks = new();

    public HarebourgFloor() : base(letsClicksThrough: true)
    {
        Title = "Atelier Dofus, salle du Comte Harebourg";
        Content = marks;
    }

    public void PlaceOver(RoomView view)
    {
        Cover(view.Bounds);
        if (IsVisible) return;
        Show();
        Cover(view.Bounds);
    }

    public void Draw(RoomView view, RoomCell? player, SpellGuide? guide) => marks.Show(view, player, guide);
}
