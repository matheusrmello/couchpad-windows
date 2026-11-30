using CouchPad.Platform.Windows;

namespace CouchPad.Core.Tests;

public sealed class PerMonitorDpiTests
{
    [Theory]
    [InlineData(100, 0)]
    [InlineData(125, 1)]
    [InlineData(150, 2)]
    [InlineData(175, 3)]
    [InlineData(200, 4)]
    public void ToDpiValue_maps_supported_percentages(int percent, int expected) =>
        Assert.Equal(expected, PerMonitorDpi.ToDpiValue(percent));

    [Theory]
    [InlineData(0)]
    [InlineData(99)]
    [InlineData(110)]
    [InlineData(176)]
    [InlineData(225)]
    [InlineData(-25)]
    public void ToDpiValue_rejects_unsupported_percentages(int percent) =>
        Assert.Equal(-1, PerMonitorDpi.ToDpiValue(percent));

    [Theory]
    [InlineData(-1, null)]
    [InlineData(0, 100)]
    [InlineData(1, 125)]
    [InlineData(2, 150)]
    [InlineData(3, 175)]
    [InlineData(4, 200)]
    public void FromDpiValue_maps_stored_values(int value, int? expected) =>
        Assert.Equal(expected, PerMonitorDpi.FromDpiValue(value));

    [Theory]
    [InlineData(-2)]
    [InlineData(5)]
    public void FromDpiValue_rejects_out_of_range_values(int value) =>
        Assert.Null(PerMonitorDpi.FromDpiValue(value));

    [Fact]
    public void Closed_loop_reaches_an_absolute_mapping()
    {
        var store = new FakeDpi(0, index => index < 0 ? 100 : 100 + (25 * index));

        Assert.True(PerMonitorDpi.ApplyCore(200, store.ReadIndex, store.Write, store.ReadEffective,
            TimeSpan.Zero, out var achieved));

        Assert.Equal(200, achieved);
        Assert.Equal(4, store.Index);
        Assert.Equal(1, store.Writes);
    }

    [Fact]
    public void Closed_loop_compensates_a_mapping_relative_to_the_recommended_scale()
    {
        // Caso medido na TV: índice 0 = 150% e +25 por índice.
        var store = new FakeDpi(0, index => index < 0 ? 150 : 150 + (25 * index));

        Assert.True(PerMonitorDpi.ApplyCore(200, store.ReadIndex, store.Write, store.ReadEffective,
            TimeSpan.Zero, out var achieved));

        Assert.Equal(200, achieved);
        Assert.Equal(2, store.Index);
        Assert.Equal(1, store.Writes);
    }

    [Fact]
    public void Closed_loop_keeps_a_scale_that_already_matches()
    {
        var store = new FakeDpi(2, index => index < 0 ? 150 : 150 + (25 * index));

        Assert.True(PerMonitorDpi.ApplyCore(200, store.ReadIndex, store.Write, store.ReadEffective,
            TimeSpan.Zero, out var achieved));

        Assert.Equal(200, achieved);
        Assert.Equal(0, store.Writes);
    }

    [Fact]
    public void Closed_loop_reaches_100_through_the_recommended_scale()
    {
        // Recomendada = 100%: índice 0 já vale 150, então só o -1 chega em 100.
        var store = new FakeDpi(0, index => index < 0 ? 100 : 150 + (25 * index));

        Assert.True(PerMonitorDpi.ApplyCore(100, store.ReadIndex, store.Write, store.ReadEffective,
            TimeSpan.Zero, out var achieved));

        Assert.Equal(100, achieved);
        Assert.Equal(-1, store.Index);
        Assert.Equal(1, store.Writes);
    }

    [Fact]
    public void Closed_loop_reports_the_closest_scale_when_the_target_is_unreachable()
    {
        // Nem a recomendada nem o índice 0 chegam abaixo de 150.
        var store = new FakeDpi(0, index => index < 0 ? 150 : 150 + (25 * index));

        Assert.True(PerMonitorDpi.ApplyCore(100, store.ReadIndex, store.Write, store.ReadEffective,
            TimeSpan.Zero, out var achieved));

        Assert.Equal(150, achieved);
        Assert.Equal(0, store.Index);
        Assert.Equal(2, store.Writes);
    }

    [Fact]
    public void Closed_loop_scans_when_the_linear_prediction_is_wrong()
    {
        var store = new FakeDpi(0, index => index < 0 ? 100 : 100 + (50 * index));

        Assert.True(PerMonitorDpi.ApplyCore(200, store.ReadIndex, store.Write, store.ReadEffective,
            TimeSpan.Zero, out var achieved));

        Assert.Equal(200, achieved);
        Assert.Equal(2, store.Index);
        Assert.Equal(3, store.Writes);
    }

    [Fact]
    public void Closed_loop_returns_false_when_the_write_fails()
    {
        var store = new FakeDpi(0, index => index < 0 ? 150 : 150 + (25 * index)) { FailWrites = true };

        Assert.False(PerMonitorDpi.ApplyCore(200, store.ReadIndex, store.Write, store.ReadEffective,
            TimeSpan.Zero, out _));
    }

    [Fact]
    public void Without_a_reader_the_nominal_index_is_written_once()
    {
        var writes = new List<int>();

        Assert.True(PerMonitorDpi.ApplyCore(200, () => 0,
            index => { writes.Add(index); return true; }, null, TimeSpan.Zero, out var achieved));

        Assert.Equal(new[] { 4 }, writes);
        Assert.Null(achieved);
    }

    [Fact]
    public void Field_mapping_1080p_at_100_percent_is_96_dpi()
    {
        // Medido na TV: recomendada 175% em 1080p, mínimo 100%.
        var info = ScaleInfo(recommended: 175, minRel: -3, maxRel: 8);

        var step = PerMonitorDpi.RelativeStepFor(100, info);

        Assert.Equal(-3, step);
        Assert.Equal(100, PerMonitorDpi.PercentFor(step!.Value, info));
        Assert.Equal(96, Dpi(PerMonitorDpi.PercentFor(step.Value, info)!.Value));
    }

    [Fact]
    public void Field_mapping_4k_at_200_percent_is_192_dpi()
    {
        // Medido na TV: recomendada 350% em 4K, mínimo 100%.
        var info = ScaleInfo(recommended: 350, minRel: -8, maxRel: 3);

        var step = PerMonitorDpi.RelativeStepFor(200, info);

        Assert.Equal(-4, step);
        Assert.Equal(200, PerMonitorDpi.PercentFor(step!.Value, info));
        Assert.Equal(192, Dpi(PerMonitorDpi.PercentFor(step.Value, info)!.Value));
    }

    [Fact]
    public void Field_mapping_4k_at_225_percent_is_216_dpi()
    {
        // Novo requisito: 4K com 225% (recomendada 350% em 4K).
        var info = ScaleInfo(recommended: 350, minRel: -8, maxRel: 3);

        var step = PerMonitorDpi.RelativeStepFor(225, info);

        Assert.Equal(-3, step);
        Assert.Equal(225, PerMonitorDpi.PercentFor(step!.Value, info));
        Assert.Equal(216, Dpi(PerMonitorDpi.PercentFor(step.Value, info)!.Value));
    }

    [Fact]
    public void Field_mapping_4k_at_225_percent_with_recommended_300_is_216_dpi()
    {
        // Segunda leitura de campo: recomendada 300% em 4K.
        var info = ScaleInfo(recommended: 300, minRel: -7, maxRel: 4);

        var step = PerMonitorDpi.RelativeStepFor(225, info);

        Assert.Equal(-2, step);
        Assert.Equal(225, PerMonitorDpi.PercentFor(step!.Value, info));
        Assert.Equal(216, Dpi(PerMonitorDpi.PercentFor(step.Value, info)!.Value));
    }

    [Fact]
    public void Relative_step_is_measured_from_the_recommended_scale()
    {
        var info = ScaleInfo(recommended: 175, minRel: -3, maxRel: 8);

        Assert.Equal(0, PerMonitorDpi.RelativeStepFor(175, info));
        Assert.Equal(1, PerMonitorDpi.RelativeStepFor(200, info));
        Assert.Equal(-1, PerMonitorDpi.RelativeStepFor(150, info));
    }

    [Fact]
    public void Unsupported_percent_clamps_to_the_monitor_limits()
    {
        var info = ScaleInfo(recommended: 175, minRel: -3, maxRel: 1);

        Assert.Equal(200, PerMonitorDpi.ClampPercent(225, info));
        Assert.Equal(100, PerMonitorDpi.ClampPercent(50, info));
        Assert.Null(PerMonitorDpi.RelativeStepFor(225, info));
    }

    [Fact]
    public void Invalid_current_scale_is_unknown_not_clamped()
    {
        var info = PerMonitorDpi.ParseScale(minRel: -8, curRel: 1234568, maxRel: 3);

        Assert.NotNull(info);
        Assert.Null(info!.Value.CurRel);
        Assert.Null(info.Value.CurrentPercent);
        Assert.Equal(350, info.Value.RecommendedPercent);
        Assert.Equal(100, info.Value.MinimumPercent);
        Assert.Equal(500, info.Value.MaximumPercent);
    }

    [Fact]
    public void Invalid_scale_range_is_rejected()
    {
        Assert.Null(PerMonitorDpi.ParseScale(minRel: 1, curRel: 0, maxRel: 2));
        Assert.Null(PerMonitorDpi.ParseScale(minRel: -1, curRel: 0, maxRel: -1));
    }

    [Fact]
    public void Out_of_range_current_scale_does_not_skip_the_write()
    {
        // Faixa em que prender o valor inválido na borda coincidiria com o alvo.
        var info = PerMonitorDpi.ParseScale(minRel: -4, curRel: 1234568, maxRel: 0)!.Value;
        var writes = new List<int>();

        Assert.True(PerMonitorDpi.SetScaleCore(200, info,
            step => { writes.Add(step); return true; },
            () => PerMonitorDpi.ParseScale(-4, 0, 0),
            null,
            out var applied));

        Assert.Equal(new[] { 0 }, writes);
        Assert.Equal(200, applied);
    }

    [Fact]
    public void Unconfirmed_scale_is_not_reported_as_the_target()
    {
        // Cenário 1920x1200: device-info inválido, GDI mede 100 com alvo 200.
        var info = PerMonitorDpi.ParseScale(minRel: -4, curRel: 1234568, maxRel: 0)!.Value;

        Assert.True(PerMonitorDpi.SetScaleCore(200, info,
            _ => true,
            () => PerMonitorDpi.ParseScale(-4, 1234568, 0),
            () => 100,
            out var applied));

        Assert.Equal(100, applied);
    }

    [Fact]
    public void Unverifiable_scale_reports_no_effective_percent()
    {
        var info = PerMonitorDpi.ParseScale(minRel: -4, curRel: 1234568, maxRel: 0)!.Value;

        Assert.True(PerMonitorDpi.SetScaleCore(200, info,
            _ => true,
            () => PerMonitorDpi.ParseScale(-4, 1234568, 0),
            null,
            out var applied));

        Assert.Null(applied);
    }

    [Fact]
    public void Gdi_confirms_the_target_when_device_info_stays_invalid()
    {
        var info = PerMonitorDpi.ParseScale(minRel: -4, curRel: 1234568, maxRel: 0)!.Value;

        Assert.True(PerMonitorDpi.SetScaleCore(200, info,
            _ => true,
            () => PerMonitorDpi.ParseScale(-4, 1234568, 0),
            () => 200,
            out var applied));

        Assert.Equal(200, applied);
    }

    [Fact]
    public void Valid_current_scale_equal_to_the_target_skips_the_write()
    {
        var info = PerMonitorDpi.ParseScale(minRel: -4, curRel: 0, maxRel: 3)!.Value;
        var writes = new List<int>();

        Assert.True(PerMonitorDpi.SetScaleCore(200, info,
            step => { writes.Add(step); return true; },
            () => info,
            null,
            out var applied));

        Assert.Empty(writes);
        Assert.Equal(200, applied);
    }

    private static PerMonitorDpi.ScaleInfo ScaleInfo(int recommended, int minRel, int maxRel)
    {
        var minAbs = Math.Abs(minRel);
        return new(minRel, 0, maxRel, recommended, recommended,
            PerMonitorDpi.ScalePercents[minAbs + minRel],
            PerMonitorDpi.ScalePercents[minAbs + maxRel]);
    }

    private static int Dpi(int percent) => percent * 96 / 100;

    private sealed class FakeDpi
    {
        private readonly Func<int, int> _percent;

        public FakeDpi(int index, Func<int, int> percent)
        {
            Index = index;
            _percent = percent;
        }

        public int Index { get; private set; }

        public int Writes { get; private set; }

        public bool FailWrites { get; init; }

        public int? ReadIndex() => Index;

        public bool Write(int index)
        {
            if (FailWrites)
                return false;

            Index = index;
            Writes++;
            return true;
        }

        public int? ReadEffective() => _percent(Index);
    }
}
