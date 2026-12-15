using Avalonia;
using Vn.App.Services;

namespace Vn.App.Views;

internal enum Placement
{
    Left, CenterX, Right, Top, CenterY, Bottom, SpaceX, SpaceY
}

/// <summary>좌표는 모두 판 단위다. 크기가 다른 글과 카드도 중심 사이가 아닌 가장자리 사이의 여백을 맞춘다.</summary>
internal static class BoardPlacement
{
    internal const int GridStep = 24;
    private static bool? _snap;

    internal static bool GridSnap
    {
        get => _snap ??= AppSettingsService.LoadGridSnap();
        set
        {
            AppSettingsService.SaveGridSnap(value);
            _snap = value;
        }
    }

    internal static Vector Snap(Point anchor, Vector delta)
    {
        static double Axis(double start, double change) => Math.Abs(change) < 0.001
            ? 0 : Math.Round((start + change) / GridStep, MidpointRounding.AwayFromZero) * GridStep - start;
        return new Vector(Axis(anchor.X, delta.X), Axis(anchor.Y, delta.Y));
    }

    // 먼저 원래 열의 바로 아래에서 찾는다. 아래쪽이 막히면 가까운 열부터 본다.
    internal static Point FreeCardSpot(Rect wanted, IEnumerable<Rect> occupied, Rect limits)
    {
        // 장애물 아래에는 새 장면 이름표가 들어갈 자리를 남긴다.
        var gap = new Thickness(24, 24, 24, 64);
        var boxes = occupied.Select(rect => rect.Inflate(gap)).OrderBy(rect => rect.Top).ToArray();

        Point? Below(double x, double y)
        {
            if (x < limits.Left || x + wanted.Width > limits.Right) return null;
            y = Math.Max(y, limits.Top);
            foreach (var box in boxes)
            {
                if (box.Top >= y + wanted.Height) break;
                if (box.Bottom > y && box.Right > x && box.Left < x + wanted.Width)
                {
                    y = box.Bottom;
                }
            }

            return y + wanted.Height <= limits.Bottom ? new Point(x, y) : null;
        }

        if (Below(wanted.X, wanted.Y) is { } spot) return spot;

        var columns = boxes.SelectMany(box => new[] { box.Right, box.Left - wanted.Width })
            .Append(wanted.X).Append(limits.Left).Distinct().OrderBy(x => Math.Abs(x - wanted.X)).ToArray();
        foreach (double y in new[] { wanted.Y, limits.Top })
        {
            foreach (double x in columns)
            {
                if (Below(x, y) is { } free) return free;
            }
        }

        // 여백까지 들어가는 자리가 없으면 기존 자동 배치 결과를 보존한다.
        return wanted.Position;
    }

    internal static Point[] Plan(IReadOnlyList<Rect> boxes, Placement command)
    {
        var positions = boxes.Select(rect => rect.TopLeft).ToArray();
        if (boxes.Count < 2)
        {
            return positions;
        }

        if (command is Placement.SpaceX or Placement.SpaceY)
        {
            if (boxes.Count < 3)
            {
                return positions;
            }

            bool horizontal = command == Placement.SpaceX;
            double Start(Rect r) => horizontal ? r.X : r.Y;
            double Size(Rect r) => horizontal ? r.Width : r.Height;
            int[] order = Enumerable.Range(0, boxes.Count).OrderBy(i => Start(boxes[i])).ToArray();
            double cursor = Start(boxes[order[0]]);
            Rect last = boxes[order[^1]];
            double room = Start(last) + Size(last) - cursor - boxes.Sum(Size);
            // 자리가 충분하면 양 끝 고정. 겹치는 배치라면 첫 요소를 두고 오른쪽이나 아래쪽으로 펼친다.
            double gap = room > 0 ? room / (boxes.Count - 1) : GridStep;
            foreach (int i in order)
            {
                Rect box = boxes[i];
                positions[i] = horizontal ? new Point(cursor, box.Y) : new Point(box.X, cursor);
                cursor += Size(box) + gap;
            }

            return positions;
        }

        var area = boxes.Aggregate((a, b) => a.Union(b));
        for (int i = 0; i < boxes.Count; i++)
        {
            Rect b = boxes[i];
            positions[i] = command switch
            {
                Placement.Left => new Point(area.Left, b.Top),
                Placement.CenterX => new Point(area.Center.X - b.Width / 2, b.Top),
                Placement.Right => new Point(area.Right - b.Width, b.Top),
                Placement.Top => new Point(b.Left, area.Top),
                Placement.CenterY => new Point(b.Left, area.Center.Y - b.Height / 2),
                Placement.Bottom => new Point(b.Left, area.Bottom - b.Height),
                _ => throw new ArgumentOutOfRangeException(nameof(command))
            };
        }

        return positions;
    }
}
