using FmEditor.Core.Editing;

namespace FmEditor.Core.Tests.Editing;

public class MemoryEditSessionTests
{
    private static MemoryEditSession WritableSession(TestWorld world)
    {
        var session = new MemoryEditSession(world.Game);
        session.EnableWrites();
        return session;
    }

    [Fact]
    public void New_session_is_read_only_and_refuses_edits()
    {
        using var world = new TestWorld();
        var session = new MemoryEditSession(world.Game);

        Assert.True(session.IsReadOnly);
        Assert.Throws<WriteProtectedException>(() => session.SetInteger(world.Jonas, "currentAbility", 150));
        Assert.Equal(142, world.Jonas.ReadInteger("currentAbility"));
    }

    [Fact]
    public void EnableWrites_fails_when_provider_has_no_write_access()
    {
        using var world = new TestWorld(canWrite: false);
        var session = new MemoryEditSession(world.Game);

        Assert.Throws<WriteProtectedException>(session.EnableWrites);
        Assert.True(session.IsReadOnly);
    }

    [Fact]
    public void SetInteger_writes_value_and_records_original_bytes()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);

        var edit = session.SetInteger(world.Jonas, "currentAbility", 150);

        Assert.Equal(150, world.Jonas.ReadInteger("currentAbility"));
        Assert.NotNull(edit);
        Assert.Equal("Player.currentAbility", edit.FieldPath);
        Assert.Equal(world.Jonas.FieldAddress("currentAbility"), edit.Address);
        Assert.Equal(new byte[] { 142, 0 }, edit.OriginalBytes);
        Assert.Equal(new byte[] { 150, 0 }, edit.NewBytes);
        Assert.Single(session.History);
    }

    [Theory]
    [InlineData("currentAbility", 201)] // max 200 laut Offset-Datei
    [InlineData("currentAbility", 0)]   // min 1
    [InlineData("morale", 101)]
    [InlineData("id", 3_000_000_000)]   // passt nicht in int32
    public void SetInteger_rejects_values_outside_field_or_type_range(string field, long value)
    {
        using var world = new TestWorld();
        var session = WritableSession(world);
        var before = world.Jonas.ReadInteger(field);

        var ex = Assert.Throws<EditValidationException>(() => session.SetInteger(world.Jonas, field, value));

        Assert.Contains(field, ex.Message, StringComparison.Ordinal);
        Assert.Equal(before, world.Jonas.ReadInteger(field));
        Assert.Empty(session.History);
    }

    [Fact]
    public void SetInteger_rejects_non_numeric_fields()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);

        Assert.Throws<EditValidationException>(() => session.SetInteger(world.Jonas, "firstName", 1));
    }

    [Fact]
    public void Writing_the_current_value_is_a_no_op()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);

        Assert.Null(session.SetInteger(world.Jonas, "currentAbility", 142));
        Assert.Empty(session.History);
    }

    [Fact]
    public void Undo_restores_original_value_and_removes_entry()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);
        session.SetInteger(world.Jonas, "currentAbility", 150);

        var result = session.Undo();

        Assert.NotNull(result);
        Assert.False(result.GameChangedValue);
        Assert.Equal(142, world.Jonas.ReadInteger("currentAbility"));
        Assert.Empty(session.History);
    }

    [Fact]
    public void Undo_with_empty_history_returns_null()
    {
        using var world = new TestWorld();

        Assert.Null(WritableSession(world).Undo());
    }

    [Fact]
    public void Consecutive_edits_of_the_same_field_are_merged()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);

        session.SetInteger(world.Jonas, "currentAbility", 150);
        session.SetInteger(world.Jonas, "currentAbility", 160);
        session.SetInteger(world.Jonas, "currentAbility", 170);

        var edit = Assert.Single(session.History);
        Assert.Equal(new byte[] { 142, 0 }, edit.OriginalBytes);
        Assert.Equal(new byte[] { 170, 0 }, edit.NewBytes);
        session.Undo();
        Assert.Equal(142, world.Jonas.ReadInteger("currentAbility"));
    }

    [Fact]
    public void Editing_back_to_the_original_value_drops_the_entry()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);

        session.SetInteger(world.Jonas, "currentAbility", 150);
        session.SetInteger(world.Jonas, "currentAbility", 142);

        Assert.Empty(session.History);
    }

    [Fact]
    public void Undo_reports_when_the_game_changed_the_value_in_between()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);
        session.SetInteger(world.Jonas, "condition", 10000);
        world.Memory.TryWrite(world.Jonas.FieldAddress("condition"), BitConverter.GetBytes((ushort)8000)); // Spiel ändert Fitness

        var result = session.Undo();

        Assert.NotNull(result);
        Assert.True(result.GameChangedValue);
        Assert.Equal(9000, world.Jonas.ReadInteger("condition"));
    }

    [Fact]
    public void Edit_after_game_changed_value_is_not_merged_into_previous_entry()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);
        session.SetInteger(world.Jonas, "condition", 10000);
        world.Memory.TryWrite(world.Jonas.FieldAddress("condition"), BitConverter.GetBytes((ushort)8000));

        session.SetInteger(world.Jonas, "condition", 9500);

        Assert.Equal(2, session.History.Count);
    }

    [Fact]
    public void UndoAll_restores_every_field_in_reverse_order()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);
        session.SetInteger(world.Jonas, "currentAbility", 150);
        session.SetInteger(world.Jonas, "morale", 100);
        session.SetInteger(world.Lukas, "potentialAbility", 180);

        var results = session.UndoAll();

        Assert.Equal(3, results.Count);
        Assert.Equal("Player.potentialAbility", results[0].Edit.FieldPath);
        Assert.Equal(142, world.Jonas.ReadInteger("currentAbility"));
        Assert.Equal(60, world.Jonas.ReadInteger("morale"));
        Assert.Equal(120, world.Lukas.ReadInteger("potentialAbility"));
        Assert.Empty(session.History);
    }

    [Fact]
    public void Undo_requires_write_mode()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);
        session.SetInteger(world.Jonas, "currentAbility", 150);
        session.DisableWrites();

        Assert.Throws<WriteProtectedException>(() => session.Undo());
        Assert.Single(session.History);
    }

    [Fact]
    public void SetDisplayValue_converts_1_to_20_scale_with_divisor()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);

        session.SetDisplayValue(world.Jonas, "finishing", 15);
        session.SetDisplayValue(world.Jonas, "consistency", 20); // ohne Divisor

        Assert.Equal(75, world.Jonas.ReadInteger("finishing"));
        Assert.Equal(20, world.Jonas.ReadInteger("consistency"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(21)]
    public void SetDisplayValue_rejects_values_outside_1_to_20(int display)
    {
        using var world = new TestWorld();
        var session = WritableSession(world);

        Assert.Throws<EditValidationException>(() => session.SetDisplayValue(world.Jonas, "finishing", display));
    }

    [Fact]
    public void SetDate_writes_fm_date()
    {
        using var world = new TestWorld();
        var session = WritableSession(world);

        session.SetDate(world.Jonas, "dateOfBirth", new DateOnly(2006, 1, 31));

        Assert.Equal(new DateOnly(2006, 1, 31), world.Jonas.ReadDate("dateOfBirth"));
    }

    [Fact]
    public void Changed_event_fires_on_edit_undo_and_mode_switch()
    {
        using var world = new TestWorld();
        var session = new MemoryEditSession(world.Game);
        var count = 0;
        session.Changed += (_, _) => count++;

        session.EnableWrites();
        session.SetInteger(world.Jonas, "currentAbility", 150);
        session.Undo();
        session.DisableWrites();

        Assert.Equal(4, count);
    }
}
