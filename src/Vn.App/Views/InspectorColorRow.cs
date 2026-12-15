using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Vn.App.Services;
using Vn.App.Theming;
using Vn.Authoring.Chapters;

namespace Vn.App.Views;

/// <summary>인스펙터의 기본 단추 뒤에 공통 팔레트와 RGB 단추를 붙이고, 선택 고리를 제자리에서 옮긴다.</summary>
internal sealed class InspectorColorRow(WrapPanel row, string prefix, double gap, Button rgb)
{
    private readonly List<(Button Button, Func<bool> Selected)> _buttons = [];
    private Button? _custom;
    private int? _color;

    public delegate void ColorPicked(int? color, bool fromChooser);
    public event ColorPicked? Picked;

    public void AddPreset(string key, Control content, string tip, Func<bool> selected, Action apply, double padding = 5)
    {
        row.Children.Add(Make(key, content, tip, () => _color is null && selected(), apply, padding));
    }

    public void AddPalette(AuthoringSession session, Func<int> current, int? chosen)
    {
        for (int slot = 1; slot <= SceneColors.Count; slot++)
        {
            row.Children.Add(Swatch(slot, slot.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        rgb.Tag = prefix + "rgb";
        rgb.Flyout = SceneColorMenu.Chooser(session, current, color => Picked?.Invoke(color, fromChooser: true));
        row.Children.Add(rgb);
        Refresh(chosen);
    }

    public void Refresh(int? color, bool keepCustom = false)
    {
        _color = color;
        if (!keepCustom)
        {
            if (_custom is not null)
            {
                row.Children.Remove(_custom);
                _buttons.RemoveAll(entry => entry.Button == _custom);
                _custom = null;
            }

            if (color is int value && SceneColors.IsCustom(value))
            {
                _custom = Swatch(value, "custom");
                row.Children.Insert(row.Children.IndexOf(rgb), _custom);
            }
        }

        foreach (var (button, selected) in _buttons)
        {
            button.BorderBrush = selected() ? Skin.Selection.Brush() : Brushes.Transparent;
        }
    }

    private Button Swatch(int color, string key) => Make(key, SceneColorMenu.Dot(color, 14),
        SceneColorMenu.NameOf(color), () => _color == color, () => Picked?.Invoke(color, fromChooser: false), 5);

    private Button Make(string key, Control content, string tip, Func<bool> selected, Action apply, double padding)
    {
        var button = new Button
        {
            Tag = prefix + key, Content = content, Padding = new Thickness(padding, 4),
            Margin = new Thickness(0, 0, gap, 4), MinHeight = 0,
            BorderThickness = new Thickness(2), Background = Brushes.Transparent
        };
        ToolTip.SetTip(button, tip);
        button.Click += (_, _) => apply();
        _buttons.Add((button, selected));
        return button;
    }
}
