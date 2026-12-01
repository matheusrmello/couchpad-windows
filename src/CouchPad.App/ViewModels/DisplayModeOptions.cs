using CouchPad.Core.Display;

namespace CouchPad.App.ViewModels;

/// <summary>Resolução escolhida para a TV; <c>Mode</c> nulo representa automático.</summary>
public sealed record TvModeOption(DisplayModeOption? Mode, string Label);

/// <summary>
/// Taxa de atualização escolhida; <c>Hz</c> nulo representa automático (mesmo
/// rótulo do seletor de resolução) para o campo nunca ficar vazio.
/// </summary>
public sealed record TvRefreshOption(int? Hz, string Label);

/// <summary>Escala do Windows; <c>Percent</c> nulo representa automático.</summary>
public sealed record TvScaleOption(int? Percent, string Label);
