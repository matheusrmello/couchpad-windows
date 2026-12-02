namespace CouchPad.App.Views;

/// <summary>
/// Plano puro do masonry: nomes dos cards por coluna, na ordem de foco (D083:
/// a ordem de Tab segue a coluna). O <see cref="MainWindow"/> só move os
/// controles conforme este plano, o que mantém a distribuição testável.
/// </summary>
public static class MainWindowLayout
{
    /// <summary>Cards de cada coluna para 3, 2 ou 1 coluna.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> Columns(int columns) => columns switch
    {
        3 =>
        [
            ["AutomationCard", "CountdownCard", "LaunchersCard"],
            ["DisplayCard", "SettingsCard"],
            ["TvCard", "TransitionCard", "GamepadCard"],
        ],
        2 =>
        [
            ["AutomationCard", "DisplayCard", "CountdownCard", "GamepadCard"],
            ["TvCard", "TransitionCard", "LaunchersCard", "SettingsCard"],
        ],
        _ =>
        [
            ["AutomationCard", "DisplayCard", "TvCard", "TransitionCard",
             "GamepadCard", "CountdownCard", "LaunchersCard", "SettingsCard"],
        ],
    };

    /// <summary>Largura mínima da área útil do card para os dois modos lado a lado.</summary>
    public const double TransitionSideBySideWidth = 360;

    public static bool TransitionSideBySide(double cardWidth) =>
        cardWidth >= TransitionSideBySideWidth;

    /// <summary>
    /// Largura útil de um card na grade: janela menos o padding, os espaçamentos
    /// entre colunas, o padding interno do card e as bordas.
    /// </summary>
    public static double CardWidth(double windowWidth, int columns)
    {
        const double windowPadding = 24 * 2;
        const double columnGap = 10;
        const double cardPaddingAndBorder = 16 * 2 + 2;
        var columnWidth = (windowWidth - windowPadding - (columns - 1) * columnGap) / columns;
        return columnWidth - cardPaddingAndBorder;
    }
}
