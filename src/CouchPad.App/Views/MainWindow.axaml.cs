using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using CouchPad.App.ViewModels;

namespace CouchPad.App.Views;

public partial class MainWindow : Window
{
    private const double WideBreakpoint = 1000;
    private const double MediumBreakpoint = 720;

    private int _columns = -1;
    private bool? _transitionSideBySide;
    private bool _entered;
    private MainWindowViewModel? _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        SizeChanged += (_, _) => ApplyLayout(Bounds.Width);

        var aboutButton = this.FindControl<Button>("AboutButton");
        if (aboutButton is not null)
        {
            aboutButton.Click += OnAboutClick;
        }

        Closed += OnClosed;
    }

    private void InitializeComponent() => AvaloniaXamlLoader.Load(this);

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_viewModel is not null)
        {
            _viewModel.FolderPickerRequested -= OnFolderPickerRequested;
        }

        _viewModel = DataContext as MainWindowViewModel;

        if (_viewModel is not null)
        {
            _viewModel.FolderPickerRequested += OnFolderPickerRequested;
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.FolderPickerRequested -= OnFolderPickerRequested;
        }
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        ApplyLayout(Bounds.Width);
        PlayEntrance();
    }

    /// <summary>
    /// Masonry de 3 colunas em ≥1000 px, 2 em 720–999 px e 1 abaixo de 720 px.
    /// Os cards são movidos entre as colunas em código conforme
    /// <see cref="MainWindowLayout"/>; a ordem de adição define a ordem de Tab.
    /// </summary>
    private void ApplyLayout(double width)
    {
        var columns = width >= WideBreakpoint ? 3 : width >= MediumBreakpoint ? 2 : 1;

        // O compacto do card Transição depende da largura útil do card, não só
        // do número de colunas (o card de 3 colunas é mais estreito que o de 1).
        ApplyTransitionLayout(MainWindowLayout.TransitionSideBySide(
            MainWindowLayout.CardWidth(width, columns)));

        if (columns == _columns)
        {
            return;
        }

        var grid = this.FindControl<Grid>("CardsGrid");
        var column0 = this.FindControl<StackPanel>("Column0");
        var column1 = this.FindControl<StackPanel>("Column1");
        var column2 = this.FindControl<StackPanel>("Column2");

        if (grid is null || column0 is null || column1 is null || column2 is null)
        {
            return;
        }

        _columns = columns;

        column0.Children.Clear();
        column1.Children.Clear();
        column2.Children.Clear();

        // Zera os índices antes de limpar as definições: com menos colunas que a
        // posição atual, o índice antigo deixaria a grade inconsistente.
        Grid.SetColumn(column0, 0);
        Grid.SetColumn(column1, 0);
        Grid.SetColumn(column2, 0);

        grid.ColumnDefinitions.Clear();
        for (var i = 0; i < columns; i++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        }

        Grid.SetColumn(column0, 0);
        column0.IsVisible = true;
        Grid.SetColumn(column1, columns >= 2 ? 1 : 0);
        column1.IsVisible = columns >= 2;
        Grid.SetColumn(column2, columns >= 3 ? 2 : 0);
        column2.IsVisible = columns >= 3;

        var panels = new[] { column0, column1, column2 };
        var plan = MainWindowLayout.Columns(columns);

        for (var column = 0; column < plan.Count; column++)
        {
            foreach (var name in plan[column])
            {
                if (this.FindControl<Control>(name) is { } card)
                {
                    panels[column].Children.Add(card);
                }
            }
        }
    }

    /// <summary>Modo de tela e modo de áudio lado a lado quando o card comporta.</summary>
    private void ApplyTransitionLayout(bool sideBySide)
    {
        if (_transitionSideBySide == sideBySide)
        {
            return;
        }

        var grid = this.FindControl<Grid>("TransitionModeGrid");
        var audio = this.FindControl<Control>("TransitionAudioMode");
        if (grid is null || audio is null)
        {
            return;
        }

        _transitionSideBySide = sideBySide;
        grid.ColumnDefinitions.Clear();
        grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        if (sideBySide)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        }

        Grid.SetColumn(audio, sideBySide ? 1 : 0);
        Grid.SetRow(audio, sideBySide ? 0 : 1);
    }

    /// <summary>
    /// Entrada discreta dos cards na primeira carga: fade de 200 ms com stagger
    /// de 24 ms por card (máximo ~370 ms). Só opacidade, para não conflitar com
    /// a elevação de hover do tema.
    /// </summary>
    private void PlayEntrance()
    {
        if (_entered)
        {
            return;
        }

        _entered = true;
        var cards = new List<Control>();

        foreach (var name in new[] { "Column0", "Column1", "Column2" })
        {
            if (this.FindControl<StackPanel>(name) is { IsVisible: true } panel)
            {
                cards.AddRange(panel.Children.OfType<Control>());
            }
        }

        for (var i = 0; i < cards.Count; i++)
        {
            _ = FadeInAsync(cards[i], i);
        }
    }

    private static async Task FadeInAsync(Control card, int index)
    {
        var animation = new Animation
        {
            Duration = TimeSpan.FromMilliseconds(200),
            Delay = TimeSpan.FromMilliseconds(index * 24),
            FillMode = Avalonia.Animation.FillMode.Both,
            Easing = new CubicEaseOut(),
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0d),
                    Setters = { new Setter(OpacityProperty, 0d) },
                },
                new KeyFrame
                {
                    Cue = new Cue(1d),
                    Setters = { new Setter(OpacityProperty, 1d) },
                },
            },
        };

        await animation.RunAsync(card);
    }

    private async void OnFolderPickerRequested(object? sender, EventArgs e)
    {
        if (_viewModel is null)
        {
            return;
        }

        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = _viewModel.ChooseFolderDialogTitle,
                AllowMultiple = false,
            });

            var path = folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
            if (!string.IsNullOrWhiteSpace(path))
            {
                _viewModel.CustomLauncherPath = path;
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or OperationCanceledException)
        {
            // Diálogo cancelado ou seletor indisponível: mantém o valor atual.
        }
    }

    private async void OnAboutClick(object? sender, RoutedEventArgs e)
    {
        var about = new AboutWindow { DataContext = DataContext };
        await about.ShowDialog(this);
    }
}
