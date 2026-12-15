using Avalonia;
using Vn.App.Services;
using Vn.Authoring.Graph;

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

    // 분기선은 대사에서 옆으로 나간다. 같은 높이 오른쪽, 왼쪽 순으로 보고, 양쪽이 막힌
    // 경우에만 가장 가까운 위아래 빈틈과 같은 줄에서 한 칸 더 비킨 자리를 비교한다.
    internal static Point? BranchSpot(Rect source, double top, Size size, IEnumerable<Rect> occupied, Rect limits)
    {
        const double gap = NodePlacement.Column - NodePlacement.CardWidth;
        const double padding = 24;
        double maxX = limits.Right - size.Width;
        double maxY = limits.Bottom - size.Height;
        if (maxX < limits.Left || maxY < limits.Top) return null;
        double y = Math.Clamp(top, limits.Top, maxY);
        var boxes = occupied.Select(box => box.Inflate(padding)).ToArray();
        Point? best = null;
        double cost = double.PositiveInfinity;

        void Consider(double x, double atY, double extraX)
        {
            // 대사 높이를 우선하되 바로 옆의 짧은 우회로 지나가는 선이 다른 카드를 가르지 않게 한다.
            double distance = Math.Abs(atY - y) + extraX;
            if (distance >= cost) return;
            best = new Point(x, atY);
            cost = distance;
        }

        foreach (bool right in new[] { true, false })
        {
            double min = right ? source.Right + padding : limits.Left;
            double max = right ? maxX : source.Left - size.Width - padding;
            if (min > max) continue;
            double x = Math.Clamp(right ? source.Right + gap : source.Left - gap - size.Width, min, max);
            if (!boxes.Any(new Rect(x, y, size.Width, size.Height).Intersects)) return new Point(x, y);

            var column = boxes.Where(b => b.Left < x + size.Width && b.Right > x);
            if (NearestGap(y, limits.Top, maxY, size.Height, column.Select(b => (b.Top, b.Bottom))) is { } nearY)
                Consider(x, nearY, 0);

            var row = boxes.Where(b => b.Top < y + size.Height && b.Bottom > y);
            if (NearestGap(x, min, max, size.Width, row.Select(b => (b.Left, b.Right))) is { } nearX)
                Consider(nearX, y, Math.Abs(nearX - x));
        }

        return best;
    }

    // 한 축에서 겹치는 구간을 합치며 빈 구간마다 원하는 좌표에 가장 가까운 끝을 확인한다.
    private static double? NearestGap(double wanted, double min, double max, double length,
        IEnumerable<(double Start, double End)> intervals)
    {
        double? before = null;
        foreach (var (start, end) in intervals.OrderBy(interval => interval.Start))
        {
            if (end <= min) continue;
            double last = Math.Min(max, start - length);
            if (last >= min)
            {
                if (last >= wanted) return Closer(Math.Max(min, wanted));
                before = last;
            }

            min = Math.Max(min, end);
            if (min > max) return before;
        }

        return Closer(Math.Max(min, wanted));

        double Closer(double after) => before is { } prior && wanted - prior < after - wanted ? prior : after;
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
