using Backpack.Core.Input;

namespace Backpack.Core.Tests;

public class TouchFrameTests
{
    private static TouchSlot Down(uint id, double x = 0.5, double y = 0.5) => new(id, true, x, y);

    private static TouchSlot Up(uint id) => new(id, false, 0, 0);

    private static TouchSlot Empty => new(0, false, 0, 0);

    [Fact]
    public void Parallel_mode_tracks_several_fingers_and_ignores_padding_slots()
    {
        var f = new TouchFrameAssembler();
        Assert.True(f.Report(2, [Down(3, 0.1, 0.2), Down(7, 0.8, 0.9), Empty, Empty, Empty]));
        Assert.Equal([3u, 7u], f.Active.Keys.Order());
        Assert.Equal((0.8, 0.9), f.Active[7]);

        // Палец 3 поднят (Tip = 0 в кадре), палец 7 сдвинулся; пустой слот с номером 0 не трогает ничего.
        Assert.True(f.Report(2, [Up(3), Down(7, 0.7, 0.9), Empty]));
        Assert.Equal([7u], f.Active.Keys);
        Assert.Equal((0.7, 0.9), f.Active[7]);

        Assert.False(f.Report(1, [Down(7, 0.7, 0.9), Empty])); // ничего не изменилось
        Assert.True(f.Report(1, [Up(7)]));
        Assert.Empty(f.Active);
    }

    [Fact]
    public void Hybrid_mode_collects_one_frame_from_several_reports()
    {
        var f = new TouchFrameAssembler();
        f.Report(5, [Down(1), Down(2)]);       // первый отчёт кадра: всего 5 контактов, в отчёте 2
        Assert.True(f.InFrame);
        f.Report(0, [Down(3), Down(4)]);
        f.Report(0, [Down(5), Empty]);         // пятый контакт и пустой слот
        Assert.False(f.InFrame);
        Assert.Equal([1u, 2u, 3u, 4u, 5u], f.Active.Keys.Order());
    }

    [Fact]
    public void Contact_missing_from_a_completed_frame_is_released()
    {
        var f = new TouchFrameAssembler();
        f.Report(2, [Down(1), Down(2)]);
        f.Report(1, [Down(2)]);                // потерянный «Tip = 0» для пальца 1
        Assert.Equal([2u], f.Active.Keys);
    }

    [Fact]
    public void Empty_frame_releases_everything()
    {
        var f = new TouchFrameAssembler();
        f.Report(2, [Down(1), Down(2)]);
        Assert.True(f.Report(0, [Empty, Empty]));
        Assert.Empty(f.Active);
    }

    [Fact]
    public void Without_contact_count_each_report_is_complete()
    {
        var f = new TouchFrameAssembler();
        f.Report(null, [Down(0, 0.2, 0.2), Up(0)]); // «Tip = 0» того же номера в другом слоте не снимает касание
        Assert.Equal([0u], f.Active.Keys);
        f.Report(null, [Up(0)]);
        Assert.Empty(f.Active);
    }

    [Fact]
    public void Coordinates_are_clamped_and_contacts_are_capped()
    {
        var f = new TouchFrameAssembler();
        var many = Enumerable.Range(0, 30).Select(i => Down((uint)i, -1, 2)).ToArray();
        f.Report(30, many);
        Assert.Equal(TouchFrameAssembler.MaxContacts, f.Active.Count);
        Assert.All(f.Active.Values, p => Assert.Equal((0.0, 1.0), p));
        Assert.True(f.Clear());
        Assert.False(f.InFrame);
    }
}
