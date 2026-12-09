using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using UnityWorld.Game.Domain;
using Xianxia.Client.Templates;

namespace Xianxia.Client.UI.Tca;

public partial class TcaEditorView
{
    private (Uri? Url, string Key, string Model) aiSettings;
    private string aiConfigurationError = "";
    private CancellationTokenSource? aiRequest;
    private long draftRevision;
    private LineEdit aiInput = null!;
    private Button aiSend = null!;
    private Label aiStatus = null!;

    private void BindAiControls()
    {
        aiInput = GetNode<LineEdit>("%AiInput");
        aiSend = GetNode<Button>("%AiSend");
        aiStatus = GetNode<Label>("%AiStatus");
        aiInput.TextChanged += _ => RefreshAiInput();
        aiInput.TextSubmitted += _ => SendAi();
        aiSend.Pressed += SendAi;
    }

    private void ReloadAiSettings()
    {
        string[] keys = ["TcaAiApiUrl", "TcaAiApiKey", "TcaAiModel"];
        var worldSettings = GlobalSettingMgr.Instance;
        var settings = worldSettings ?? new GlobalSettingMgr(GameBootstrap.ResolveDataRoot());
        aiSettings = default;
        try
        {
            // 首页和独立工具启动都可能没有世界，临时加载后立即释放配置管理器。
            if (worldSettings == null) settings.Init();
            var values = keys.Select(ReadSetting).ToArray();
            var missing = keys.Where((_, index) => values[index].Length == 0).ToArray();
            if (missing.Length > 0)
                aiConfigurationError = $"请在 GlobalSetting.json 填写 {string.Join("、", missing)}。";
            else if (!Uri.TryCreate(values[0], UriKind.Absolute, out var url) ||
                url.Scheme is not ("http" or "https") || url.Host.Length == 0)
                aiConfigurationError = "TcaAiApiUrl 需要完整的 HTTP 或 HTTPS 请求地址。";
            else
            {
                aiSettings = (url, values[1], values[2]);
                aiConfigurationError = "";
            }
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            aiConfigurationError = "无法读取 GlobalSetting.json，请检查 API 配置是否使用 StringValue。";
        }
        finally
        {
            if (worldSettings == null) settings.End();
        }
        RefreshAiInput();

        string ReadSetting(string key)
        {
            try { return settings.GetString(key).Trim(); }
            catch (KeyNotFoundException) { return ""; }
        }
    }

    private void RefreshAiInput(string? message = null, bool error = false)
    {
        string? guidance = aiRequest != null ? "正在请 AI 填写属性…"
            : aiConfigurationError.Length > 0 ? aiConfigurationError
            : effects?.Complete != true ? "先补齐当前组合的效果槽。"
            : string.IsNullOrWhiteSpace(aiInput.Text) ? "填好卡名或设计意图后发送。" : null;
        aiStatus.Text = guidance ?? message ?? "发送后可在右侧检查并调整属性。";
        aiStatus.AddThemeColorOverride("font_color", error || aiConfigurationError.Length > 0 ? Red : GetThemeColor("font_color", "Label"));
        aiSend.TooltipText = guidance ?? "";
        aiSend.Disabled = guidance != null;
    }

    private async void SendAi()
    {
        string intent = aiInput.Text.Trim();
        if (aiRequest != null || aiSettings.Url is not { } url || effects is not { Complete: true } currentEffects ||
            intent.Length == 0)
        {
            RefreshAiInput();
            return;
        }

        using var request = new CancellationTokenSource();
        aiRequest = request;
        long revision = draftRevision;
        RefreshAiInput();
        string? message = null;
        bool error = false;
        try
        {
            string prompt = TcaCardAutofill.BuildUserMessage(intent, currentEffects, card, cultivation, catalog);
            string reply = await TcaAiClient.CompleteAsync(url, aiSettings.Key, aiSettings.Model,
                TcaCardAutofill.Instructions, prompt, request.Token);
            if (!ReferenceEquals(aiRequest, request)) return;

            // 套用前检查版本，用户在等待回复时仍可继续操作工作台。
            if (revision != draftRevision)
            {
                message = "草稿已变化，请对当前组合重新发送。";
                return;
            }
            var filled = TcaCardAutofill.Prepare(reply, intent, currentEffects.Template, card, cultivation, catalog);
            card = filled.Card;
            cultivation = filled.Cultivation;
            RenderProperties();
            MarkPropertiesEdited();
            message = cultivation == null ? $"已填写「{card.DisplayName}」的卡牌属性。"
                : $"已填写「{card.DisplayName}」的卡牌与功法属性。";
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested)
        {
        }
        catch (Exception failure)
        {
            error = revision == draftRevision;
            message = !error ? "草稿已变化，请对当前组合重新发送。"
                : failure is InvalidDataException ? failure.Message : "AI 填写失败，请检查配置或重新发送。";
        }
        finally
        {
            if (ReferenceEquals(aiRequest, request))
            {
                aiRequest = null;
                RefreshAiInput(message, error);
            }
        }
    }
}
