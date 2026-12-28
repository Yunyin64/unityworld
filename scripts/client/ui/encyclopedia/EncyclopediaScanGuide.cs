using Godot;
using System;
using System.Linq;
using System.Text.Json;

namespace Xianxia.Client.UI;

/// <summary>翻看四册功法的示例格序。这里只标记同一批的格子，不创建角色或执行扫描。</summary>
public partial class EncyclopediaScanGuide : PanelContainer
{
    // Order 按图上从左到右、从上到下排列，0 为盘外空白。Ends 是各批最后一格的编号。
    private sealed record Example(string Title, string Method, string[] Terms, int[] Order, int[] Ends, string Note);

    private Example[] examples = null!;
    private Example active = null!;
    private Button[] modes = [];
    private readonly Button[] cells = new Button[25];
    private readonly Control[] indents = new Control[5];
    private int batch;

    internal void ShowFor(string? term)
    {
        examples ??= JsonSerializer.Deserialize<Example[]>(FileAccess.GetFileAsString("res://assets/encyclopedia/scan_examples.json"))!;
        var match = examples.FirstOrDefault(example => example.Terms.Contains(term));
        Visible = match != null;
        if (match == null) return;
        if (modes.Length == 0) CreateControls();
        SelectExample(match);
    }

    private void CreateControls()
    {
        GetNode<Button>("%PreviousBatch").Pressed += () => SelectBatch(batch - 1);
        GetNode<Button>("%NextBatch").Pressed += () => SelectBatch(batch + 1);
        var modeBar = GetNode<HFlowContainer>("%Modes");
        var template = GetNode<Button>("%Mode");
        modes = examples.Select(example =>
        {
            var button = (Button)template.Duplicate();
            button.UniqueNameInOwner = false;
            button.Text = example.Title;
            button.TooltipText = $"查看《{example.Method}》的扫描顺序";
            button.Pressed += () => SelectExample(example);
            modeBar.AddChild(button);
            button.Show();
            return button;
        }).ToArray();

        var grid = GetNode<VBoxContainer>("%Grid");
        var rowTemplate = GetNode<HBoxContainer>("%Row");
        for (int y = 0; y < 5; y++)
        {
            var row = (HBoxContainer)rowTemplate.Duplicate();
            row.UniqueNameInOwner = false;
            grid.AddChild(row);
            var first = row.GetNode<Button>("Number");
            indents[y] = row.GetNode<Control>("Indent");
            for (int x = 0; x < 5; x++)
            {
                int index = y * 5 + x;
                var cell = x == 0 ? first : (Button)first.Duplicate(0);
                if (x > 0) row.AddChild(cell);
                cells[index] = cell;
                cell.Pressed += () => SelectBatch(BatchOf(active.Order[index]));
            }
            if (y % 2 == 0) row.MoveChild(indents[y], -1);
            row.Show();
        }
    }

    private int BatchOf(int number) => Array.FindIndex(active.Ends, end => number <= end);

    private void SelectExample(Example example)
    {
        active = example;
        for (int i = 0; i < modes.Length; i++)
            modes[i].SetPressedNoSignal(examples[i] == example);

        GetNode<Label>("%Method").Text = $"《{example.Method}》";
        GetNode<Label>("%Note").Text = example.Note;
        // 方盘各行等长，奇数行向右错半格。六角盘的短行居中就已错开半格。
        foreach (var indent in indents) indent.Visible = !example.Order.Contains(0);
        for (int i = 0; i < cells.Length; i++)
        {
            int number = example.Order[i];
            var cell = cells[i];
            cell.Visible = number != 0;
            if (!cell.Visible) continue;
            int group = BatchOf(number);
            int step = number - (group == 0 ? 0 : example.Ends[group - 1]);
            cell.Text = number.ToString();
            cell.TooltipText = (i == 12 ? "主功法　" : "") + $"第 {group + 1} 批 · 批内第 {step} 格";
        }
        SelectBatch(0);
    }

    private void SelectBatch(int index)
    {
        batch = index;
        int start = batch == 0 ? 0 : active.Ends[batch - 1];
        int end = active.Ends[batch];
        for (int i = 0; i < cells.Length; i++)
            cells[i].SetPressedNoSignal(active.Order[i] > start && active.Order[i] <= end);
        GetNode<Label>("%Step").Text = $"第 {batch + 1} / {active.Ends.Length} 批　共 {end - start} 格";
        GetNode<Button>("%PreviousBatch").Disabled = batch == 0;
        GetNode<Button>("%NextBatch").Disabled = batch + 1 == active.Ends.Length;
    }
}
