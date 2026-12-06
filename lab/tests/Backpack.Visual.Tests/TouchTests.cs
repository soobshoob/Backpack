using System.Text.Json.Nodes;
using Backpack.Visual.Mouse;
using Backpack.Visual.Settings;

namespace Backpack.Visual.Tests;

public class TouchTests
{
    [Fact]
    public void Touch_settings_round_trip_and_default_when_missing()
    {
        var s = LabSettings.Default with { Touch = new TouchSettings(true, 80, new ThemeColor(1, 2, 3, 4), new ThemeColor(5, 6, 7), 0) };
        var read = SettingsSerializer.Read(SettingsSerializer.Write(s));
        Assert.Empty(read.Problems);
        Assert.Equal(s.Touch, read.Settings.Touch);

        var json = JsonNode.Parse(SettingsSerializer.Write(s))!.AsObject();
        json.Remove("touch");
        var old = SettingsSerializer.Read(json.ToJsonString());
        Assert.Empty(old.Problems);
        Assert.Equal(TouchSettings.Default, old.Settings.TouchOrDefault);
        Assert.False(old.Settings.TouchOrDefault.Enabled);
    }

    [Fact]
    public void Touch_settings_out_of_range_fall_back_with_a_problem()
    {
        var json = JsonNode.Parse(SettingsSerializer.Write(LabSettings.Default))!.AsObject();
        json["touch"] = new JsonObject { ["enabled"] = true, ["size"] = 9999, ["fadeMs"] = 100, ["extra"] = 1 };
        var read = SettingsSerializer.Read(json.ToJsonString());
        Assert.True(read.Settings.TouchOrDefault.Enabled);
        Assert.Equal(TouchSettings.Default.Size, read.Settings.TouchOrDefault.Size);
        Assert.Equal(100, read.Settings.TouchOrDefault.FadeMs);
        Assert.Equal(2, read.Problems.Count);
    }

    [Fact]
    public void Mouse_icon_hides_under_touch_until_the_mouse_moves()
    {
        var g = new TouchCursorGate();
        Assert.False(g.Update(false, (10, 10), 0));        // мышь — значок виден
        Assert.True(g.Update(true, (500, 300), 100));      // палец: указатель прыгнул под него — скрыт
        Assert.True(g.Update(true, (520, 310), 116));
        Assert.True(g.Update(false, (524, 312), 132));     // отпуск: указатель ещё доходит до последней точки
        Assert.True(g.Update(false, (526, 313), 200));
        Assert.True(g.Update(false, (526, 313), 1000));    // стоит на месте касания — скрыт
        Assert.False(g.Update(false, (527, 313), 1016));   // мышь сдвинулась — снова виден
    }

    [Fact]
    public void Press_zooms_from_the_factor_to_one_and_release_follows_the_chosen_effect()
    {
        var s = TouchSettings.Default with { ZoomFactor = 2, ReleaseZoom = 0, ZoomMs = 100, ReleaseZoomMs = 100, FadeMs = 200, Release = TouchRelease.Fade };
        Assert.Equal((2.0, 1.0, false), TouchPointsController.Animate(s, 0, null, 1, 0));            // нажатие: начальный масштаб
        Assert.Equal(1.0, TouchPointsController.Animate(s, 0, null, 1, 100).Scale);                   // через ZoomMs — обычный размер
        Assert.InRange(TouchPointsController.Animate(s, 0, null, 1, 50).Scale, 1.0, 2.0);

        // Затухание: масштаб не меняется, прозрачность падает, конец через FadeMs.
        var fade = TouchPointsController.Animate(s, 0, 500, 1, 600);
        Assert.Equal((1.0, 0.5), (fade.Scale, fade.Opacity));
        Assert.True(TouchPointsController.Animate(s, 0, 500, 1, 700).Done);

        // Масштаб: без прозрачности, к масштабу отпуска (свой, не масштаб нажатия) за ZoomMs; отпуск посреди нажатия — от текущего.
        var z = s with { Release = TouchRelease.Zoom };
        Assert.Equal((1.5, 1.0, false), TouchPointsController.Animate(z, 0, 500, 1.5, 500));
        Assert.InRange(TouchPointsController.Animate(z, 0, 500, 1, 550).Scale, 0.0, 1.0);    // сжимается к 0, а не растёт к 2
        Assert.True(TouchPointsController.Animate(z, 0, 500, 1, 600).Done);

        // Оба: круг убирается, когда закончилась более длинная анимация.
        var both = s with { Release = TouchRelease.FadeAndZoom };
        var mid = TouchPointsController.Animate(both, 0, 500, 1, 650);
        Assert.False(mid.Done);
        Assert.Equal(0.0, mid.Scale);
        Assert.Equal(0.25, mid.Opacity, 3);
        Assert.True(TouchPointsController.Animate(both, 0, 500, 1, 700).Done);

        // Своя длительность отпуска: масштаб длиннее затухания — круг виден, пока он не доиграл.
        var slow = both with { ReleaseZoomMs = 400 };
        Assert.False(TouchPointsController.Animate(slow, 0, 500, 1, 750).Done);
        Assert.True(TouchPointsController.Animate(slow, 0, 500, 1, 900).Done);
        Assert.Equal(1.0, TouchPointsController.Animate(slow, 0, null, 1, 100).Scale);          // нажатие — по ZoomMs

        // Без масштаба (1×) и без времени — сразу обычный размер и сразу исчезает.
        var none = TouchSettings.Default with { ZoomFactor = 1, ZoomMs = 0, FadeMs = 0, ReleaseZoomMs = 0 };
        Assert.Equal(1.0, TouchPointsController.Animate(none, 0, null, 1, 0).Scale);
        Assert.True(TouchPointsController.Animate(none, 0, 10, 1, 10).Done);
    }

    [Fact]
    public void New_touch_settings_round_trip()
    {
        var s = LabSettings.Default with { Touch = TouchSettings.Default with { OutlineWidth = 0, ZoomFactor = 0.4, ReleaseZoom = 1.7, ZoomMs = 600, ReleaseZoomMs = 900, Release = TouchRelease.FadeAndZoom } };
        var read = SettingsSerializer.Read(SettingsSerializer.Write(s));
        Assert.Empty(read.Problems);
        Assert.Equal(s.Touch, read.Settings.Touch);
    }

    [Fact]
    public void Controller_shows_a_circle_per_finger_fades_released_ones_and_hides_for_privacy()
    {
        Sta.Run(() =>
        {
            var spots = new List<TouchSpot>();
            bool allowed = true;
            var active = new List<bool>();
            var c = new TouchPointsController(() => spots.ToArray(), () => allowed) { ShowOnScreen = false };
            c.ActiveChanged += active.Add;
            c.Apply(TouchSettings.Default);
            Assert.False(c.IsRunning);                    // по умолчанию выключено — источник не нужен

            c.Apply(TouchSettings.Default with { Enabled = true, FadeMs = 60_000 });
            Assert.True(c.IsRunning);
            Assert.Equal([true], active);

            spots.AddRange([new TouchSpot(1, 100, 100), new TouchSpot(2, 300, 200), new TouchSpot(3, 500, 300)]);
            c.Tick();
            Assert.Equal(3, c.Shown);

            spots.RemoveAt(0);
            c.Tick();
            Assert.Equal(3, c.Shown);                     // отпущенный ещё гаснет (FadeMs санитизируется до 2000)

            allowed = false;                              // поле пароля: всё скрыто сразу
            c.Tick();
            Assert.Equal(0, c.Shown);
            allowed = true;
            c.Tick();
            Assert.Equal(2, c.Shown);

            c.Apply(TouchSettings.Default with { Enabled = true, FadeMs = 0, Release = TouchRelease.Fade });
            spots.Clear();
            c.Tick();
            Assert.Equal(0, c.Shown);                     // без затухания — сразу

            c.Suppressed = true;
            Assert.False(c.IsRunning);
            c.Dispose();
            Assert.Equal([true, false], active);
        });
    }
}
