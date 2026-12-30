namespace Ahnentafel.Core.Tree;

public enum TreeDirection { Descendants, Ancestors }

public readonly record struct LayoutRect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public bool Contains(double x, double y) => x >= X && x <= Right && y >= Y && y <= Bottom;
    public bool Intersects(LayoutRect other) =>
        X < other.Right && other.X < Right && Y < other.Bottom && other.Y < Bottom;
}

public sealed class TreeBox
{
    public required long PersonId { get; init; }
    public required int Level { get; init; }
    public required LayoutRect Bounds { get; init; }
    public bool IsSpouse { get; init; }
    public bool IsRoot { get; init; }
    /// <summary>Die Person kommt mehrfach im Baum vor.</summary>
    public bool IsRepeated { get; set; }
}

public readonly record struct TreeLine(double X1, double Y1, double X2, double Y2);

public readonly record struct TreePoint(double X, double Y);

public sealed class TreeLayout
{
    public const double BoxWidth = 210;
    public const double BoxHeight = 70;
    public const double LevelGap = 60;
    public const double SpouseGap = 16;
    public const double SiblingGap = 20;
    public const int MaxLevels = 15;

    public List<TreeBox> Boxes { get; } = [];
    public List<TreeLine> Lines { get; } = [];
    /// <summary>Mittelpunkte der Ehezeichen zwischen Partnern.</summary>
    public List<TreePoint> MarriageMarks { get; } = [];
    public double Width => Boxes.Count == 0 ? 0 : Boxes.Max(b => b.Bounds.Right);
    public double Height => Boxes.Count == 0 ? 0 : Boxes.Max(b => b.Bounds.Bottom);
}

public static class TreeBuilder
{
    private sealed class Node
    {
        public required long PersonId { get; init; }
        public List<long> Spouses { get; } = [];
        /// <summary>Source: 0 = Kästchen der Person, 1..n = Kästchen des Ehepartners.</summary>
        public List<(int Source, Node Node)> Children { get; } = [];
        public double Height { get; set; }

        public int BoxCount => 1 + Spouses.Count;
        public double UnitHeight => BoxCount * TreeLayout.BoxHeight + (BoxCount - 1) * TreeLayout.SpouseGap;
        public double ChildrenHeight =>
            Children.Count == 0 ? 0 : Children.Sum(c => c.Node.Height) + (Children.Count - 1) * TreeLayout.SiblingGap;
    }

    /// <summary>Baut den Baum von links nach rechts. Die Ausgangsperson ist Ebene 1.</summary>
    public static TreeLayout Build(
        long rootId, TreeDirection direction, int levels,
        IReadOnlyCollection<Person> persons, IReadOnlyCollection<Marriage> marriages)
    {
        var layout = new TreeLayout();
        var byId = persons.ToDictionary(p => p.Id);
        if (!byId.TryGetValue(rootId, out var root)) return layout;
        levels = Math.Clamp(levels, 1, TreeLayout.MaxLevels);

        var node = direction == TreeDirection.Descendants
            ? Descendants(root, 1)
            : Ancestors(root, 1);
        Measure(node);
        Place(node, 1, 0, layout, direction);

        foreach (var group in layout.Boxes.GroupBy(b => b.PersonId).Where(g => g.Count() > 1))
            foreach (var box in group)
                box.IsRepeated = true;
        return layout;

        Node Ancestors(Person person, int level)
        {
            var result = new Node { PersonId = person.Id };
            if (level >= levels) return result;
            foreach (var parentId in new[] { person.FatherId, person.MotherId })
            {
                if (parentId is { } id && byId.TryGetValue(id, out var parent))
                    result.Children.Add((0, Ancestors(parent, level + 1)));
            }
            return result;
        }

        Node Descendants(Person start, int startLevel)
        {
            var childrenOf = persons
                .SelectMany(p => new[] { p.FatherId, p.MotherId }.OfType<long>().Select(parent => (parent, p)))
                .ToLookup(x => x.parent, x => x.p);
            var expanded = new HashSet<long>();
            return Visit(start, startLevel);

            Node Visit(Person person, int level)
            {
                var result = new Node { PersonId = person.Id };
                result.Spouses.AddRange(marriages
                    .Where(m => m.Involves(person.Id))
                    .OrderBy(m => m.Date is null).ThenBy(m => m.Date).ThenBy(m => m.Id)
                    .Select(m => m.PartnerOf(person.Id))
                    .Where(byId.ContainsKey)
                    .Distinct());

                // Jede Person wird nur einmal aufgeklappt (Ehen unter Verwandten).
                if (level >= levels || !expanded.Add(person.Id)) return result;

                var children = childrenOf[person.Id]
                    .Select(child =>
                    {
                        var other = child.FatherId == person.Id ? child.MotherId : child.FatherId;
                        var source = other is { } o ? result.Spouses.IndexOf(o) + 1 : 0;
                        return (Source: source, Child: child);
                    })
                    .OrderBy(c => c.Source)
                    .ThenBy(c => c.Child.BirthDate is null).ThenBy(c => c.Child.BirthDate)
                    .ThenBy(c => c.Child.Id)
                    .ToList();

                foreach (var (source, child) in children)
                    result.Children.Add((source, Visit(child, level + 1)));
                return result;
            }
        }
    }

    private static void Measure(Node node)
    {
        foreach (var (_, child) in node.Children) Measure(child);
        node.Height = Math.Max(node.UnitHeight, node.ChildrenHeight);
    }

    /// <returns>Kästchen der Person des Knotens.</returns>
    private static TreeBox Place(Node node, int level, double top, TreeLayout layout, TreeDirection direction)
    {
        var x = (level - 1) * (TreeLayout.BoxWidth + TreeLayout.LevelGap);
        var unitTop = top + (node.Height - node.UnitHeight) / 2;
        var unit = new List<TreeBox>();

        for (var i = 0; i < node.BoxCount; i++)
        {
            var y = unitTop + i * (TreeLayout.BoxHeight + TreeLayout.SpouseGap);
            var box = new TreeBox
            {
                PersonId = i == 0 ? node.PersonId : node.Spouses[i - 1],
                Level = level,
                Bounds = new LayoutRect(x, y, TreeLayout.BoxWidth, TreeLayout.BoxHeight),
                IsSpouse = i > 0,
                IsRoot = level == 1 && i == 0,
            };
            unit.Add(box);
            layout.Boxes.Add(box);
            if (i > 0)
                layout.MarriageMarks.Add(new TreePoint(x + TreeLayout.BoxWidth / 2, y - TreeLayout.SpouseGap / 2));
        }

        var childTop = top + (node.Height - node.ChildrenHeight) / 2;
        var targets = new List<(int Source, TreeBox Box)>();
        foreach (var (source, child) in node.Children)
        {
            targets.Add((source, Place(child, level + 1, childTop, layout, direction)));
            childTop += child.Height + TreeLayout.SiblingGap;
        }

        var groups = targets.GroupBy(t => t.Source).OrderBy(g => g.Key).ToList();
        for (var g = 0; g < groups.Count; g++)
        {
            var source = unit[groups[g].Key].Bounds;
            var fromY = source.Y + source.Height / 2;
            // Jede Elterngruppe bekommt eine eigene senkrechte Linie.
            var busX = source.Right + TreeLayout.LevelGap * (groups.Count - g) / (groups.Count + 1);
            var ys = groups[g].Select(t => t.Box.Bounds.Y + t.Box.Bounds.Height / 2).ToList();

            layout.Lines.Add(new TreeLine(source.Right, fromY, busX, fromY));
            layout.Lines.Add(new TreeLine(busX, Math.Min(fromY, ys.Min()), busX, Math.Max(fromY, ys.Max())));
            foreach (var y in ys)
                layout.Lines.Add(new TreeLine(busX, y, x + TreeLayout.BoxWidth + TreeLayout.LevelGap, y));
        }

        return unit[0];
    }
}
