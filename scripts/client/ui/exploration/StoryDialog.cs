using System;
using System.Collections.Generic;
using Godot;
using UnityWorld.Game.Domain;
using UnityWorld.Game.World;

namespace Xianxia.Client.UI.Exploration;

/// <summary>显示当前修士的一次遭遇，只向上层提交所点选项的身份。</summary>
public partial class StoryDialog : Control
{
    internal StoryPrompt? Prompt { get; private set; }
    internal event Action<StoryPrompt, string>? Chosen;
    internal event Action? PrepareRequested;

    /// <summary>滚动正文和按钮各自占用窗口内的空间。</summary>
    public override void _Ready()
    {
        Resized += FitPaper;
        GetNode<Button>("%Prepare").Pressed += Prepare;
        FitPaper();
    }

    private void FitPaper()
    {
        GetNode<PanelContainer>("%Paper").CustomMinimumSize = new Vector2(
            Mathf.Clamp(Size.X - 48f, 0f, 696f), Mathf.Clamp(Size.Y - 48f, 0f, 448f));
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
        GetNode<Button>("%Prepare").Pressed -= Prepare;
        Prompt = null;
    }
}
