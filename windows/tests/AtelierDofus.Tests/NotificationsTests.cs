using AtelierDofus.App.ViewModels;

namespace AtelierDofus.Tests;

public sealed class NotificationsTests
{
    private readonly Notifications notifications = new();

    [Fact]
    public void A_message_shown_by_an_undo_stays_with_its_own_undo()
    {
        var isPutBack = false;
        notifications.Show("2 ventes ajoutées", () => notifications.Show("2 ventes annulées", () => isPutBack = true));

        notifications.UndoCommand.Execute(null);
        Assert.Equal(("2 ventes annulées", true), (notifications.Message, notifications.CanUndo));

        notifications.UndoCommand.Execute(null);
        Assert.Equal((true, null, false), (isPutBack, notifications.Message, notifications.CanUndo));
    }
}
