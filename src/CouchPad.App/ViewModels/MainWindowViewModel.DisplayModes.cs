using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CouchPad.Core.Display;

namespace CouchPad.App.ViewModels;

/// <summary>
/// Seletores de resolução, taxa de atualização e escala da TV. A preferência é
/// gravada no perfil ativo e espelhada no topo das settings; sem modos
/// enumerados, a preferência existente é preservada (fail-safe). Selecionar
/// "Automático" com modos disponíveis limpa resolução/refresh e mantém a escala.
/// </summary>
public partial class MainWindowViewModel
{
    private IReadOnlyList<DisplayModeOption> _displayModes = [];

    /// <summary>Modos que o EDID da TV anuncia; vazio quando não há EDID.</summary>
    private IReadOnlyList<DisplayModeOption> _tvAdvertisedModes = [];

    /// <summary>
    /// Evita que a seleção programática de "Automático" (carga, troca de perfil,
    /// reenumeração) zere a preferência gravada no perfil.
    /// </summary>
    private bool _suppressDisplayPreferenceSync;

    /// <summary>
    /// Verdadeiro somente quando o usuário escolhe "Automático" no seletor de
    /// resolução. Uma seleção automática programática (carga, troca de perfil,
    /// modo salvo fora da enumeração) preserva a preferência gravada.
    /// </summary>
    private bool _autoModeChosenByUser;

    private bool HasEnumeratedDisplayModes => _displayModes.Count > 0;

    public ObservableCollection<TvModeOption> TvModes { get; } = new();

    [ObservableProperty]
    private TvModeOption? _selectedTvMode;

    public ObservableCollection<TvRefreshOption> TvRefreshOptions { get; } = new();

    [ObservableProperty]
    private TvRefreshOption? _selectedTvRefresh;

    public ObservableCollection<TvScaleOption> TvScaleOptions { get; } = new();

    [ObservableProperty]
    private TvScaleOption? _selectedTvScale;

    [ObservableProperty]
    private string? _tvModesStatus;

    public bool IsTvRefreshEnabled => SelectedTvMode?.Mode is not null && TvRefreshOptions.Count > 0;

    /// <summary>Preferência efetiva das seleções atuais; tudo nulo = automático.</summary>
    public DisplayPreference CurrentDisplayPreference
    {
        get
        {
            if (SelectedTvMode?.Mode is { } mode)
            {
                return new DisplayPreference(
                    mode.Width,
                    mode.Height,
                    SelectedTvRefresh?.Hz,
                    SelectedTvScale?.Percent ?? SelectedEnvironmentProfile?.TvScalePercent);
            }

            if (SelectedEnvironmentProfile is { TvWidth: { } width, TvHeight: { } height } profile)
            {
                return new DisplayPreference(
                    width,
                    height,
                    profile.TvRefreshHz,
                    SelectedTvScale?.Percent ?? profile.TvScalePercent);
            }

            // Sem resolução/refresh a preferência é automática, mas a escala
            // escolhida (ou a já salva) continua valendo.
            if ((SelectedTvScale?.Percent ?? SelectedEnvironmentProfile?.TvScalePercent) is { } scale)
            {
                return new DisplayPreference(null, null, null, scale);
            }

            return DisplayPreference.Auto;
        }
    }

    private void LoadDisplayModes()
    {
        var wasLoading = _isLoadingSettings;
        var wasSuppressed = _suppressDisplayPreferenceSync;
        _isLoadingSettings = true;
        _suppressDisplayPreferenceSync = true;
        try
        {
            var previousMode = SelectedTvMode?.Mode;
            IReadOnlyList<DisplayModeOption> discovered;
            try
            {
                discovered = _discoverDisplayModes?.Invoke() ?? [];
            }
            catch
            {
                discovered = [];
            }

            IReadOnlyList<DisplayModeOption> advertised;
            try
            {
                advertised = _discoverAdvertisedDisplayModes?.Invoke() ?? [];
            }
            catch
            {
                advertised = [];
            }

            _tvAdvertisedModes = advertised
                .Where(mode => mode.Width > 0 && mode.Height > 0 && mode.RefreshHz > 0)
                .ToArray();

            // O seletor da TV oferece só Full HD e 4K; as demais resoluções que
            // o driver enumera continuam fora do dropdown, sem mexer no serviço
            // de enumeração nem no apply.
            _displayModes = discovered
                .Where(mode => mode.Width > 0 && mode.Height > 0 && mode.RefreshHz > 0 &&
                    DisplayPreference.IsSupportedResolution(mode.Width, mode.Height))
                .OrderByDescending(mode => (long)mode.Width * mode.Height)
                .ThenByDescending(mode => mode.RefreshHz)
                .ToArray();

            RebuildTvModeOptions(previousMode);
            RefreshTvRefreshOptions(SelectedTvRefresh?.Hz);
            RebuildTvScaleOptions(SelectedTvScale?.Percent);
        }
        finally
        {
            _isLoadingSettings = wasLoading;
            _suppressDisplayPreferenceSync = wasSuppressed;
        }
    }

    /// <summary>Uma entrada por resolução (maior Hz representante), área desc.</summary>
    private void RebuildTvModeOptions(DisplayModeOption? previousMode)
    {
        TvModes.Clear();
        TvModes.Add(new TvModeOption(null, _localization["display.tv_auto"]));
        foreach (var option in TvModeAdvertisement.BuildTvModeLabels(
                     _displayModes,
                     _tvAdvertisedModes,
                     _localization["display.mode_not_advertised"]))
        {
            TvModes.Add(option);
        }

        var match = previousMode is { } previous
            ? TvModes.FirstOrDefault(option => option.Mode is { } mode &&
                mode.Width == previous.Width && mode.Height == previous.Height)
            : null;
        SelectedTvMode = match ?? TvModes[0];
        TvModesStatus = _displayModes.Count == 0 ? _localization["display.tv_mode_unavailable"] : null;
    }

    private void RefreshTvRefreshOptions(int? preferredHz)
    {
        var mode = SelectedTvMode?.Mode;
        TvRefreshOptions.Clear();
        if (mode is null)
        {
            // Resolução Automática: não há taxa para escolher, mas o campo mostra
            // "Automático" (mesmo rótulo da resolução) em vez de uma caixa vazia.
            TvRefreshOptions.Add(new TvRefreshOption(null, _localization["display.tv_auto"]));
            SelectedTvRefresh = TvRefreshOptions[0];
        }
        else
        {
            foreach (var hz in _displayModes
                         .Where(option => option.Width == mode.Width && option.Height == mode.Height)
                         .Select(option => option.RefreshHz)
                         .Distinct()
                         .OrderByDescending(hz => hz))
            {
                TvRefreshOptions.Add(new TvRefreshOption(hz, $"{hz} Hz"));
            }

            SelectedTvRefresh = preferredHz is { } preferred
                ? TvRefreshOptions.FirstOrDefault(option => option.Hz == preferred) ?? TvRefreshOptions.FirstOrDefault()
                : TvRefreshOptions.FirstOrDefault();
        }

        OnPropertyChanged(nameof(IsTvRefreshEnabled));
    }

    private void RebuildTvScaleOptions(int? preferredPercent)
    {
        TvScaleOptions.Clear();
        TvScaleOptions.Add(new TvScaleOption(null, _localization["display.tv_auto"]));

        var mode = SelectedTvMode?.Mode;
        foreach (var percent in DisplayPreference.ScalePercentsFor(mode?.Width, mode?.Height))
        {
            TvScaleOptions.Add(new TvScaleOption(percent, string.Format(_localization["display.tv_scale_value"], percent)));
        }

        // Valor salvo fora da lista do modo atual (ex.: perfil 4K a 225 visto em
        // 1080p) continua selecionado em vez de zerar o perfil.
        if (preferredPercent is { } preferred &&
            TvScaleOptions.All(option => option.Percent != preferred))
        {
            TvScaleOptions.Add(new TvScaleOption(preferred, string.Format(_localization["display.tv_scale_value"], preferred)));
        }

        SelectedTvScale = preferredPercent is { } value
            ? TvScaleOptions.FirstOrDefault(option => option.Percent == value) ?? TvScaleOptions[0]
            : TvScaleOptions[0];
    }

    /// <summary>Reaplica os rótulos localizados sem perder as seleções atuais.</summary>
    private void RelocalizeDisplayOptions()
    {
        var wasLoading = _isLoadingSettings;
        _isLoadingSettings = true;
        try
        {
            RebuildTvModeOptions(SelectedTvMode?.Mode);
            RebuildTvScaleOptions(SelectedTvScale?.Percent);
            RefreshTvRefreshOptions(SelectedTvRefresh?.Hz);
        }
        finally
        {
            _isLoadingSettings = wasLoading;
        }
    }

    private void ApplyProfileDisplayPreference(EnvironmentProfileOption profile)
    {
        var wasSuppressed = _suppressDisplayPreferenceSync;
        _suppressDisplayPreferenceSync = true;
        try
        {
            var match = profile.TvWidth is { } width && profile.TvHeight is { } height
                ? TvModes.FirstOrDefault(option => option.Mode is { } mode &&
                    mode.Width == width && mode.Height == height)
                : null;
            SelectedTvMode = match ?? TvModes.FirstOrDefault();
            _autoModeChosenByUser = false;
            RefreshTvRefreshOptions(profile.TvRefreshHz);
            RebuildTvScaleOptions(profile.TvScalePercent);
        }
        finally
        {
            _suppressDisplayPreferenceSync = wasSuppressed;
        }
    }

    private void SyncSelectedProfileDisplayPreference(EnvironmentProfileOption profile)
    {
        // Carga e troca de perfil são programáticas: a preferência gravada não
        // pode ser zerada por uma seleção "Automático" que só reflete o estado.
        if (_suppressDisplayPreferenceSync)
        {
            return;
        }

        if (SelectedTvMode?.Mode is { } mode)
        {
            profile.TvWidth = mode.Width;
            profile.TvHeight = mode.Height;
            profile.TvRefreshHz = SelectedTvRefresh?.Hz;
        }
        else if (_autoModeChosenByUser)
        {
            // "Automático" escolhido explicitamente pelo usuário: limpa
            // resolução e refresh do perfil. Sem modos enumerados o perfil
            // mantém o que já tinha (fail-safe).
            profile.TvWidth = null;
            profile.TvHeight = null;
            profile.TvRefreshHz = null;
        }

        // A escala é gravada sempre, mesmo sem modos enumerados.
        profile.TvScalePercent = SelectedTvScale?.Percent ?? profile.TvScalePercent;
    }

    private void ResetDisplaySelections()
    {
        SelectedTvMode = TvModes.FirstOrDefault(option => option.Mode is null);
        RefreshTvRefreshOptions(null);
        RebuildTvScaleOptions(null);
        _autoModeChosenByUser = false;
    }

    partial void OnSelectedTvModeChanged(TvModeOption? value)
    {
        if (_isLoadingSettings)
        {
            return;
        }

        _autoModeChosenByUser = value?.Mode is null;

        var wasLoading = _isLoadingSettings;
        _isLoadingSettings = true;
        try
        {
            RefreshTvRefreshOptions(SelectedTvRefresh?.Hz);
            // A lista de escalas depende da resolução: 4K acrescenta 225/250/300.
            RebuildTvScaleOptions(SelectedTvScale?.Percent);
        }
        finally
        {
            _isLoadingSettings = wasLoading;
        }

        SyncSelectedProfileFromSelection();
        PersistSettings();
    }

    partial void OnSelectedTvRefreshChanged(TvRefreshOption? value)
    {
        if (_isLoadingSettings)
        {
            return;
        }

        SyncSelectedProfileFromSelection();
        PersistSettings();
    }

    partial void OnSelectedTvScaleChanged(TvScaleOption? value)
    {
        if (_isLoadingSettings)
        {
            return;
        }

        SyncSelectedProfileFromSelection();
        PersistSettings();
    }
}
