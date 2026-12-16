using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;

namespace ThixScribe.Core.Business;

/// <summary>
/// The think board of a project: cards with thoughts, questions and ideas anywhere on a large surface, lines between them. Cards can stand for
/// an element of the world (a character, a place …). Every change checks the project first (AccessGuard); a line only joins two cards of
/// the same project.
/// </summary>
public static class BoardService
{
    public const int MaxTextLength = 4_000;
    public const double BoardSize = 6_000;

    public static List<BoardCard> Cards(Guid projectId) => ScribeStore.Load<BoardCard>(projectId);

    public static List<BoardLink> Links(Guid projectId)
    {
        var cards = Cards(projectId).Select(card => card.Id).ToHashSet();
        return ScribeStore.Load<BoardLink>(projectId).Where(link => cards.Contains(link.FromId) && cards.Contains(link.ToId)).ToList();
    }

    public static BoardCard AddCard(Guid projectId, double x, double y, string text = "", int colorIndex = 0, Guid? elementId = null)
    {
        AccessGuard.EnsureWritable(projectId);
        if (elementId is { } id)
        {
            AccessGuard.EnsureInProject<StoryElement>(id, projectId, T("Dieser Eintrag", "This entry"));
        }

        var now = AppClock.Stamp();
        var card = new BoardCard
        {
            ProjectId = projectId,
            Text = CheckText(text),
            X = Clamp(x),
            Y = Clamp(y),
            ColorIndex = CheckColor(colorIndex),
            ElementId = elementId,
            CreateDate = now,
            UpdateDate = now,
        };
        ScribeStore.Save(card);
        Changed(EntityKind.Card, projectId, card.Id);
        return card;
    }

    public static BoardCard UpdateCard(Guid id, string text, int colorIndex)
    {
        var (card, project) = AccessGuard.EnsureWritable<BoardCard>(id, T("Diese Karte", "This card"));
        var updated = card with { Text = CheckText(text), ColorIndex = CheckColor(colorIndex), UpdateDate = AppClock.Stamp() };
        ScribeStore.Save(updated);
        Changed(EntityKind.Card, project.Id, id);
        return updated;
    }

    public static BoardCard MoveCard(Guid id, double x, double y, double? width = null)
    {
        var (card, project) = AccessGuard.EnsureWritable<BoardCard>(id, T("Diese Karte", "This card"));
        var updated = card with { X = Clamp(x), Y = Clamp(y), Width = Math.Clamp(width ?? card.Width, 120, 600), UpdateDate = AppClock.Stamp() };
        ScribeStore.Save(updated);
        Changed(EntityKind.Card, project.Id, id);
        return updated;
    }

    /// <summary>Deletes a card with its lines.</summary>
    public static void DeleteCard(Guid id)
    {
        var (card, project) = AccessGuard.EnsureWritable<BoardCard>(id, T("Diese Karte", "This card"));
        var now = AppClock.Stamp();
        var keep = SyncService.IsConnected;
        ScribeStore.InTransaction(() =>
        {
            foreach (var link in ScribeStore.Load<BoardLink>(project.Id).Where(link => link.FromId == id || link.ToId == id))
            {
                ScribeStore.Delete(EntityKind.Link, link.Id, now, keep);
            }

            ScribeStore.Delete(EntityKind.Card, card.Id, now, keep);
        });
        Changed(EntityKind.Card, project.Id, null);
    }

    /// <summary>A line between two cards (one per pair: joining them again changes the word on it).</summary>
    public static BoardLink Link(Guid fromId, Guid toId, string label = "")
    {
        if (fromId == toId)
        {
            throw new BusinessException(T("Eine Karte lässt sich nicht mit sich selbst verbinden.", "A card cannot be connected to itself."));
        }

        var (from, project) = AccessGuard.EnsureWritable<BoardCard>(fromId, T("Diese Karte", "This card"));
        AccessGuard.EnsureInProject<BoardCard>(toId, project.Id, T("Die andere Karte", "The other card"));
        label = (label ?? "").Trim();
        if (label.Length > 60)
        {
            throw new BusinessException(T("Die Beschriftung darf höchstens 60 Zeichen haben.", "A label can have at most 60 characters."), nameof(BoardLink.Label));
        }

        var now = AppClock.Stamp();
        var existing = ScribeStore.Load<BoardLink>(project.Id)
            .FirstOrDefault(link => (link.FromId == fromId && link.ToId == toId) || (link.FromId == toId && link.ToId == fromId));
        var saved = existing is null
            ? new BoardLink { ProjectId = project.Id, FromId = from.Id, ToId = toId, Label = label, CreateDate = now, UpdateDate = now }
            : existing with { Label = label, UpdateDate = now };
        ScribeStore.Save(saved);
        Changed(EntityKind.Link, project.Id, saved.Id);
        return saved;
    }

    public static void Unlink(Guid linkId)
    {
        var (link, project) = AccessGuard.EnsureWritable<BoardLink>(linkId, T("Diese Verbindung", "This connection"));
        ScribeStore.Delete(EntityKind.Link, link.Id, AppClock.Stamp(), SyncService.IsConnected);
        Changed(EntityKind.Link, project.Id, null);
    }

    private static string CheckText(string? text)
    {
        text = (text ?? "").Trim();
        if (text.Length > MaxTextLength)
        {
            throw new BusinessException(F("Der Text einer Karte darf höchstens {0} Zeichen haben.", "The text of a card can have at most {0} characters.", MaxTextLength), nameof(BoardCard.Text));
        }

        return text;
    }

    private static int CheckColor(int colorIndex) => colorIndex is >= 0 and <= 7
        ? colorIndex
        : throw new BusinessException(T("Diese Farbe gibt es nicht.", "This color does not exist."), nameof(BoardCard.ColorIndex));

    private static double Clamp(double value) => Math.Clamp(double.IsFinite(value) ? value : 0, 0, BoardSize - 120);

    private static void Changed(EntityKind kind, Guid projectId, Guid? id)
    {
        DataEvents.Raise(kind, projectId, id);
        SyncService.Kick();
    }
}
