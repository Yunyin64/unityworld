using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Xianxia.Client.ArtLibrary;

/// <summary>作者包中的图片标定。数组坐标采用原图左上角为原点的像素空间。</summary>
internal sealed class ArtDraft
{
    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true
    };

    /// <summary>素材的稳定标识。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>素材库中的显示名称。</summary>
    public string Name { get; set; } = "";
    /// <summary>生成的普通 PNG，路径相对作者包。</summary>
    public string Image { get; set; } = "";
    /// <summary>包内原图的相对路径。</summary>
    public string SourceImage { get; set; } = "";
    /// <summary>原图的像素宽和高。</summary>
    public int[] SourceSize { get; set; } = [];
    /// <summary>工作矩形的左、上、宽和高。</summary>
    public int[] Canvas { get; set; } = [];
    /// <summary>素材库的用途分类。</summary>
    public string Category { get; set; } = "未分类";
    /// <summary>标定部位。</summary>
    public string? Part { get; set; }
    /// <summary>角色自身的左右侧。</summary>
    public string? Side { get; set; }
    /// <summary>使用的标准模板标识。</summary>
    public string? TemplateId { get; set; }
    /// <summary>按关节名记录的原图坐标。</summary>
    public Dictionary<string, float[]>? Anchors { get; set; }

    internal void SetPaths()
    {
        Image = $"src/art/{Id}.png";
        SourceImage = $"sources/{Id}.png";
    }

    internal ArtDraft Copy() => JsonSerializer.Deserialize<ArtDraft>(JsonSerializer.Serialize(this, Json), Json)!;

    internal void Validate()
    {
        ArtPackageStore.CheckId(Id);
        if (string.IsNullOrWhiteSpace(Name)) throw new InvalidOperationException("请填写素材名称。");
        if (SourceSize.Length != 2 || SourceSize.Any(v => v <= 0)) throw new InvalidOperationException("原图尺寸无效。");
        if (Canvas.Length != 4 || Canvas[2] < 1 || Canvas[3] < 1)
            throw new InvalidOperationException("裁切后画布的宽、高必须大于零。");
        ArtPackageStore.CheckSize(Canvas[2], Canvas[3]);
    }
}
