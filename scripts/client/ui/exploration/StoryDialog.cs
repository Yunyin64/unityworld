using System;
using System.Collections.Generic;
using Godot;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;

namespace Xianxia.Client.UI.Exploration;

/// <summary>显示当前修士的一次遭遇，只向上层提交所点选项的身份。</summary>
public partial class StoryDialog : Control
{
    private PanelContainer paper = null!;
    private Vector2 paperSize;
    private Vector2 contentSize;
    internal StoryPrompt? Prompt { get; private set; }
    internal event Action<StoryPrompt, string>? Chosen;
    internal event Action? PrepareRequested;

    /// <summary>滚动正文和按钮各自占用窗口内的空间。</summary>
    public override void _Ready()
    {
        paper = GetNode<PanelContainer>("%Paper");
        paperSize = paper.CustomMinimumSize;
        contentSize = paperSize;
        Resized += FitPaper;
        GetNode<Button>("%Prepare").Pressed += Prepare;
        FitPaper();
    }

    private void FitPaper()
    {
        // 设计尺寸由场景决定。窄窗口保留四周留白，正文和选项仍各自滚动。
        paper.CustomMinimumSize = (Size - Vector2.One * 48).Clamp(Vector2.Zero, contentSize);
    }

    internal void Open(StoryPrompt prompt, WorldDate date)
    {
        Prompt = prompt;
        Render(date, prompt.Title, prompt.Text, prompt.Options, id => Chosen?.Invoke(prompt, id));
    }

    internal void Render(WorldDate date, string title, string text, IReadOnlyList<StoryPrompt.Choice> options,
        Action<string> choose)
    {
        Show();
        // 短遭遇留出两侧人物和地貌，长篇与多选项仍使用完整阅读区。
        contentSize = text.Length <= 60 && !text.Contains('\n') && options.Count == 1
            ? paperSize * new Vector2(.9f, .56f) : paperSize;
        FitPaper();
        GetNode<Label>("%StoryTitle").Text = title;
        GetNode<Label>("%StoryDate").Text = date.ToString();
        GetNode<Label>("%StoryText").Text = text;
        GetNode<ScrollContainer>("%Reading").ScrollVertical = 0;
        GetNode<Control>("%Rejection").Hide();
        var choices = GetNode<VBoxContainer>("%Choices");
        foreach (Node child in choices.GetChildren())
        {
            choices.RemoveChild(child);
            child.QueueFree();
        }

        var scroll = GetNode<ScrollContainer>("%ChoiceScroll");
        scroll.ScrollVertical = 0;
        scroll.CustomMinimumSize = new Vector2(0f, Math.Min(3, options.Count) * 62f);
        foreach (var choice in options)
        {
            var button = new Button
            {
                Text = choice.Text,
                TooltipText = choice.Text,
                CustomMinimumSize = new Vector2(0f, 54f),
                ThemeTypeVariation = "DisplayPrimaryActionHeading",
                MouseDefaultCursorShape = CursorShape.PointingHand,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            button.Pressed += () =>
            {
                if (button.IsVisibleInTree()) choose(choice.Id);
            };
            choices.AddChild(button);
        }
        choices.GetChild<Button>(0).GrabFocus();
    }

    internal void ShowIssue(string message)
    {
        GetNode<Label>("%Reason").Text = message;
        GetNode<Control>("%Rejection").Show();
    }

    private void Prepare() => PrepareRequested?.Invoke();

    /// <summary>遮罩也消耗指针事件，滚轮不传给地图。</summary>
    public override void _GuiInput(InputEvent input) => AcceptEvent();

    /// <summary>未由按钮处理的快捷键不能在底层触发行程或关闭其他窗口。</summary>
    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (IsVisibleInTree()) GetViewport().SetInputAsHandled();
    }

    /// <summary>放开本次答复引用。</summary>
    public override void _ExitTree()
    {
        Resized -= FitPaper;
        // 子按钮已随弹窗离树，销毁时由 Godot 释放它持有的信号连接。
        Prompt = null;
    }
}
