using FmEditor.Core.Editing;

namespace FmEditor.Core.Tests.Editing;

public class EditJournalTests
{
    private static MemoryEditSession WritableSession(TestWorld world)
    {
        var session = new MemoryEditSession(world.Game);
        session.EnableWrites();
        return session;
    }

    [Fact]
    public void Edits_are_logged_with_owner_label_and_old_and_new_value()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);

        using (session.Context("Jonas Brenner"))
        {
            session.SetInteger(world.Jonas, "currentAbility", 150);
            session.SetInteger(world.Jonas, "currentAbility", 155); // wird zusammengefasst
        }

        session.SetInteger(world.Lukas, "currentAbility", 95);

        Assert.Equal(2, session.Journal.Count);
        var jonas = session.Journal[0];
        Assert.Equal("Jonas Brenner", jonas.Owner);
        Assert.Equal("currentAbility", jonas.Field);
        Assert.Equal("142", jonas.OldText);
        Assert.Equal("155", jonas.NewText);
        Assert.Equal(EditStatus.Pending, jonas.Status);
        Assert.Equal("Player", session.Journal[1].Owner); // ohne Kontext: Struct-Name
    }

    [Fact]
    public void Attribute_values_show_display_and_raw_value()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);

        session.SetDisplayValue(world.Jonas, "finishing", 18);

        var entry = Assert.Single(session.Journal);
        Assert.Equal("16 (78)", entry.OldText);
        Assert.Equal("18 (90)", entry.NewText);
    }

    [Fact]
    public void UndoEntry_takes_back_a_single_edit_out_of_order()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);
        session.SetInteger(world.Jonas, "currentAbility", 150);
        session.SetInteger(world.Jonas, "morale", 90);

        var ca = session.Journal[0];
        Assert.True(session.CanUndoEntry(ca));
        session.UndoEntry(ca);

        Assert.Equal(142, world.Jonas.ReadInteger("currentAbility"));
        Assert.Equal(90, world.Jonas.ReadInteger("morale"));
        Assert.Equal(EditStatus.Undone, ca.Status);
        Assert.Single(session.History);
        Assert.False(session.CanUndoEntry(ca));
    }

    [Fact]
    public void Older_entry_of_the_same_field_cannot_be_undone_alone()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);
        session.SetInteger(world.Jonas, "currentAbility", 150);
        session.MarkSaved();
        session.SetInteger(world.Jonas, "currentAbility", 160);

        Assert.Equal(2, session.Journal.Count);
        Assert.Equal(EditStatus.Saved, session.Journal[0].Status);
        Assert.False(session.CanUndoEntry(session.Journal[0]));
        Assert.True(session.CanUndoEntry(session.Journal[1]));
        Assert.Throws<EditValidationException>(() => session.UndoEntry(session.Journal[0]));
    }

    [Fact]
    public void Undo_truncate_and_clear_update_the_journal()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);
        session.SetInteger(world.Jonas, "currentAbility", 150);
        session.SetInteger(world.Jonas, "morale", 90);
        session.SetInteger(world.Lukas, "currentAbility", 95);

        session.Undo();
        session.TruncateHistory(1);

        Assert.Equal([EditStatus.Pending, EditStatus.Discarded, EditStatus.Undone], session.Journal.Select(e => e.Status));
        session.ClearJournal();
        Assert.Single(session.Journal);
    }

    [Fact]
    public void Typing_the_original_value_again_marks_the_entry_undone()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);
        session.SetInteger(world.Jonas, "currentAbility", 150);
        session.SetInteger(world.Jonas, "currentAbility", 142);

        Assert.Equal(EditStatus.Undone, Assert.Single(session.Journal).Status);
        Assert.Empty(session.History);
    }

    [Fact]
    public void DiscardPending_drops_unsaved_edits_but_keeps_saved_ones()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);
        session.SetInteger(world.Jonas, "currentAbility", 150);
        session.MarkSaved();
        session.SetInteger(world.Jonas, "morale", 90);

        session.DiscardPending();

        Assert.Equal([EditStatus.Saved, EditStatus.Discarded], session.Journal.Select(e => e.Status));
        Assert.Single(session.History);
    }
}
