using CouchPad.App.Views;

namespace CouchPad.App.Tests;

/// <summary>
/// O plano do masonry é puro e testável: garante a distribuição aprovada e que
/// nenhum card some ou duplica em nenhum breakpoint.
/// </summary>
public sealed class MainWindowLayoutTests
{
    private static readonly string[] AllCards =
    [
        "AutomationCard",
        "CountdownCard",
        "LaunchersCard",
        "DisplayCard",
        "SettingsCard",
        "TvCard",
        "TransitionCard",
        "GamepadCard",
    ];

    [Fact]
    public void Three_columns_follow_the_approved_distribution()
    {
        var columns = MainWindowLayout.Columns(3);

        Assert.Equal(3, columns.Count);
        Assert.Equal(new[] { "AutomationCard", "CountdownCard", "LaunchersCard" }, columns[0]);
        Assert.Equal(new[] { "DisplayCard", "SettingsCard" }, columns[1]);
        Assert.Equal(new[] { "TvCard", "TransitionCard", "GamepadCard" }, columns[2]);
    }

    [Fact]
    public void Two_columns_keep_the_reading_order()
    {
        var columns = MainWindowLayout.Columns(2);

        Assert.Equal(new[] { "AutomationCard", "DisplayCard", "CountdownCard", "GamepadCard" }, columns[0]);
        Assert.Equal(new[] { "TvCard", "TransitionCard", "LaunchersCard", "SettingsCard" }, columns[1]);
    }

    [Fact]
    public void One_column_uses_the_usage_order()
    {
        var columns = Assert.Single(MainWindowLayout.Columns(1));

        Assert.Equal(
            new[]
            {
                "AutomationCard", "DisplayCard", "TvCard", "TransitionCard",
                "GamepadCard", "CountdownCard", "LaunchersCard", "SettingsCard",
            },
            columns);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(2)]
    [InlineData(1)]
    public void Every_card_appears_exactly_once(int columnCount)
    {
        var flat = MainWindowLayout.Columns(columnCount).SelectMany(column => column).ToArray();

        Assert.Equal(AllCards.Length, flat.Length);
        Assert.Equal(AllCards.Order(StringComparer.Ordinal), flat.Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(1020, 3, false)]
    [InlineData(1920, 3, true)]
    [InlineData(780, 2, false)]
    [InlineData(1280, 2, true)]
    [InlineData(640, 1, true)]
    public void Transition_modes_are_side_by_side_only_when_the_card_is_wide_enough(
        int windowWidth, int columns, bool sideBySide)
    {
        var cardWidth = MainWindowLayout.CardWidth(windowWidth, columns);

        Assert.Equal(sideBySide, MainWindowLayout.TransitionSideBySide(cardWidth));
    }
}
