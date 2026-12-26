namespace ExTachie;

/// <summary>PSD のレイヤーかフォルダ1つの、表示・非表示の変更。Path は最上位からの場所（<see cref="Rendering.Psd.PsdNode.Path"/>）。</summary>
public sealed record PsdLayerOverride(string Path, bool IsVisible);

/// <summary>以前の形式。フォルダの中で選んだレイヤー。保存済みのプロジェクトを読み込むためだけに残している。</summary>
public sealed record PsdPartSelection(string Folder, string Layer);
