namespace Ahnentafel.Core.Tree;

public enum TreeDirection { Descendants, Ancestors, Both }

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
    public const double MinBoxWidth = 230;
    public const double MaxBoxWidth = 380;
    public const double BoxHeight = 84;
    public const double LevelGap = 60;
    public const double SpouseGap = 16;
    public const double SiblingGap = 20;
    public const int MaxLevels = 15;

    /// <summary>Alle Kästchen eines Baums sind gleich breit.</summary>
    public double BoxWidth { get; init; } = MinBoxWidth;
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
        IReadOnlyCollection<Person> persons, IReadOnlyCollection<Marriage> marriages) =>
        direction == TreeDirection.Both
            ? BuildBoth(rootId, levels, levels, persons, marriages)
            : FitBoxes(persons, width => BuildOneWay(rootId, direction, levels, persons, marriages, width));

    /// <summary>
    /// Vorfahren links, Nachfahren rechts, Geschwister und Halbgeschwister über und unter der
    /// Ausgangsperson. Die Ausgangsperson ist in beide Richtungen Ebene 1.
    /// </summary>
    public static TreeLayout BuildBoth(
        long rootId, int ancestorLevels, int descendantLevels,
        IReadOnlyCollection<Person> persons, IReadOnlyCollection<Marriage> marriages) =>
        FitBoxes(persons, width =>
            BuildBoth(rootId, ancestorLevels, descendantLevels, persons, marriages, width));

    /// <summary>Verbreitert die Kästchen, wenn ein Text der dargestellten Personen nicht hineinpasst.</summary>
    private static TreeLayout FitBoxes(IReadOnlyCollection<Person> persons, Func<double, TreeLayout> build)
    {
        var layout = build(TreeLayout.MinBoxWidth);
        var shown = layout.Boxes.Select(b => b.PersonId).ToHashSet();
        var width = TreeRenderer.BoxWidthFor(persons.Where(p => shown.Contains(p.Id)));
        return width > layout.BoxWidth ? build(width) : layout;
    }

    private static TreeLayout BuildOneWay(
        long rootId, TreeDirection direction, int levels,
        IReadOnlyCollection<Person> persons, IReadOnlyCollection<Marriage> marriages, double boxWidth)
    {
        var layout = new TreeLayout { BoxWidth = boxWidth };
        var byId = persons.ToDictionary(p => p.Id);
        if (!byId.TryGetValue(rootId, out var root)) return layout;
        levels = Math.Clamp(levels, 1, TreeLayout.MaxLevels);

        var node = direction == TreeDirection.Descendants
            ? Descendants(root, 1)
            : Ancestors(root, 1, levels, byId);
        Measure(node);
        Place(node, 1, 0, layout);

        MarkRepeated(layout);
        return layout;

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

    private static TreeLayout BuildBoth(
        long rootId, int ancestorLevels, int descendantLevels,
        IReadOnlyCollection<Person> persons, IReadOnlyCollection<Marriage> marriages, double boxWidth)
    {
        var byId = persons.ToDictionary(p => p.Id);
        if (!byId.TryGetValue(rootId, out var root)) return new TreeLayout();
        ancestorLevels = Math.Clamp(ancestorLevels, 1, TreeLayout.MaxLevels);

        var layout = BuildOneWay(rootId, TreeDirection.Descendants, descendantLevels, persons, marriages, boxWidth);
        var rootBox = layout.Boxes.Single(b => b.IsRoot);
        var unit = layout.Boxes.Where(b => b.Level == 1).ToList();
        var unitTop = unit.Min(b => b.Bounds.Y);
        var unitBottom = unit.Max(b => b.Bounds.Bottom);

        long? father = root.FatherId is { } f && byId.ContainsKey(f) ? f : null;
        long? mother = root.MotherId is { } m && byId.ContainsKey(m) ? m : null;
        var siblings = persons
            .Where(p => p.Id != rootId)
            .Select(p => (Person: p,
                SharesFather: father is not null && p.FatherId == father,
                SharesMother: mother is not null && p.MotherId == mother))
            .Where(s => s.SharesFather || s.SharesMother)
            .ToList();

        // Halbgeschwister gibt es nur, wenn beide Eltern bekannt sind und nur eines davon gemeinsam ist.
        bool IsHalf((Person Person, bool SharesFather, bool SharesMother) s) =>
            father is not null && mother is not null && s.SharesFather != s.SharesMother;

        static IEnumerable<Person> ByBirth(IEnumerable<Person> list) =>
            list.OrderBy(p => p.BirthDate is null).ThenBy(p => p.BirthDate).ThenBy(p => p.Id);

        var paternal = ByBirth(siblings.Where(s => IsHalf(s) && s.SharesFather).Select(s => s.Person)).ToList();
        var maternal = ByBirth(siblings.Where(s => IsHalf(s) && s.SharesMother).Select(s => s.Person)).ToList();
        var full = ByBirth(siblings.Where(s => !IsHalf(s)).Select(s => s.Person).Append(root)).ToList();
        var rootIndex = full.IndexOf(root);

        TreeBox AddSibling(Person person, double top)
        {
            var box = new TreeBox
            {
                PersonId = person.Id,
                Level = 1,
                Bounds = new LayoutRect(0, top, boxWidth, TreeLayout.BoxHeight),
            };
            layout.Boxes.Add(box);
            return box;
        }

        const double step = TreeLayout.BoxHeight + TreeLayout.SiblingGap;
        var above = paternal.Concat(full.Take(rootIndex)).ToList();
        var below = full.Skip(rootIndex + 1).Concat(maternal).ToList();
        var boxes = new Dictionary<long, TreeBox> { [rootId] = rootBox };
        for (var i = 0; i < above.Count; i++)
            boxes[above[i].Id] = AddSibling(above[i], unitTop - (above.Count - i) * step);
        for (var i = 0; i < below.Count; i++)
            boxes[below[i].Id] = AddSibling(below[i], unitBottom + TreeLayout.SiblingGap + i * step);

        // Eltern samt Vorfahren zunächst nach rechts aufbauen und dann nach links spiegeln.
        var ancestors = new TreeLayout { BoxWidth = boxWidth };
        var parentBoxes = new Dictionary<long, TreeBox>();
        var nextTop = 0.0;
        foreach (var id in new[] { father, mother }.OfType<long>())
        {
            if (ancestorLevels < 2) break;
            var node = Ancestors(byId[id], 2, ancestorLevels, byId);
            Measure(node);
            parentBoxes[id] = Place(node, 2, nextTop, ancestors);
            nextTop += node.Height + TreeLayout.SiblingGap;
        }
        // Auf die Vollgeschwister zentriert: So liegen die Linien zu den Halbgeschwistern väterlicher-
        // und mütterlicherseits nie übereinander.
        var groupCenter = (Math.Min(unitTop, full.Min(p => boxes[p.Id].Bounds.Y)) +
                           Math.Max(unitBottom, full.Max(p => boxes[p.Id].Bounds.Bottom))) / 2;
        var offset = groupCenter - (nextTop - TreeLayout.SiblingGap) / 2;
        CopyInto(layout, ancestors, mirror: true, dx: 0, offset);

        static double Center(TreeBox box) => box.Bounds.Y + box.Bounds.Height / 2;

        void Connect(double busX, IEnumerable<long?> parents, List<Person> children, bool toRoot)
        {
            var childYs = children.Select(c => Center(boxes[c.Id])).ToList();
            var sourceYs = new List<double>();
            foreach (var id in parents.OfType<long>())
            {
                if (!parentBoxes.TryGetValue(id, out var parent)) continue;
                var y = Center(parent) + offset;
                sourceYs.Add(y);
                layout.Lines.Add(new TreeLine(-TreeLayout.LevelGap, y, busX, y));
            }
            // Ohne angezeigte Eltern werden Halbgeschwister direkt mit der Ausgangsperson verbunden.
            if (sourceYs.Count == 0 && toRoot)
            {
                childYs.Add(Center(rootBox));
            }
            if (childYs.Count + sourceYs.Count < 2) return;

            var all = childYs.Concat(sourceYs).ToList();
            layout.Lines.Add(new TreeLine(busX, all.Min(), busX, all.Max()));
            foreach (var y in childYs)
                layout.Lines.Add(new TreeLine(busX, y, 0, y));
        }

        // Die Linie der Vollgeschwister liegt am nächsten bei den Kästchen, damit sie sich nicht mit den
        // Halbgeschwisterlinien kreuzt. Väterlich und mütterlich haben je eine eigene Linie.
        Connect(-TreeLayout.LevelGap / 4, [father, mother], full, toRoot: false);
        if (paternal.Count > 0) Connect(-TreeLayout.LevelGap * 3 / 4, [father], paternal, toRoot: true);
        if (maternal.Count > 0) Connect(-TreeLayout.LevelGap / 2, [mother], maternal, toRoot: true);

        var minX = Math.Min(layout.Boxes.Min(b => b.Bounds.X),
            layout.Lines.Select(l => Math.Min(l.X1, l.X2)).DefaultIfEmpty(0).Min());
        var minY = layout.Boxes.Min(b => b.Bounds.Y);
        var result = new TreeLayout { BoxWidth = boxWidth };
        CopyInto(result, layout, mirror: false, -minX, -minY);
        MarkRepeated(result);
        return result;
    }

    /// <param name="mirror">Spiegelt an der Mitte der ersten Spalte.</param>
    private static void CopyInto(TreeLayout target, TreeLayout source, bool mirror, double dx, double dy)
    {
        double X(double x) => (mirror ? source.BoxWidth - x : x) + dx;

        target.Boxes.AddRange(source.Boxes.Select(b => new TreeBox
        {
            PersonId = b.PersonId,
            Level = b.Level,
            Bounds = b.Bounds with { X = (mirror ? -b.Bounds.X : b.Bounds.X) + dx, Y = b.Bounds.Y + dy },
            IsSpouse = b.IsSpouse,
            IsRoot = b.IsRoot,
        }));
        target.Lines.AddRange(source.Lines.Select(l => new TreeLine(X(l.X1), l.Y1 + dy, X(l.X2), l.Y2 + dy)));
        target.MarriageMarks.AddRange(source.MarriageMarks.Select(p => new TreePoint(X(p.X), p.Y + dy)));
    }

    private static void MarkRepeated(TreeLayout layout)
    {
        foreach (var group in layout.Boxes.GroupBy(b => b.PersonId).Where(g => g.Count() > 1))
            foreach (var box in group)
                box.IsRepeated = true;
    }

    private static Node Ancestors(Person person, int level, int levels, Dictionary<long, Person> byId)
    {
        var result = new Node { PersonId = person.Id };
        if (level >= levels) return result;
        foreach (var parentId in new[] { person.FatherId, person.MotherId })
        {
            if (parentId is { } id && byId.TryGetValue(id, out var parent))
                result.Children.Add((0, Ancestors(parent, level + 1, levels, byId)));
        }
        return result;
    }

    private static void Measure(Node node)
    {
        foreach (var (_, child) in node.Children) Measure(child);
        node.Height = Math.Max(node.UnitHeight, node.ChildrenHeight);
    }

    /// <returns>Kästchen der Person des Knotens.</returns>
    private static TreeBox Place(Node node, int level, double top, TreeLayout layout)
    {
        var x = (level - 1) * (layout.BoxWidth + TreeLayout.LevelGap);
        var unitTop = top + (node.Height - node.UnitHeight) / 2;
        var unit = new List<TreeBox>();

        for (var i = 0; i < node.BoxCount; i++)
        {
            var y = unitTop + i * (TreeLayout.BoxHeight + TreeLayout.SpouseGap);
            var box = new TreeBox
            {
                PersonId = i == 0 ? node.PersonId : node.Spouses[i - 1],
                Level = level,
                Bounds = new LayoutRect(x, y, layout.BoxWidth, TreeLayout.BoxHeight),
                IsSpouse = i > 0,
                IsRoot = level == 1 && i == 0,
            };
            unit.Add(box);
            layout.Boxes.Add(box);
            if (i > 0)
                layout.MarriageMarks.Add(new TreePoint(x + layout.BoxWidth / 2, y - TreeLayout.SpouseGap / 2));
        }

        var childTop = top + (node.Height - node.ChildrenHeight) / 2;
        var targets = new List<(int Source, TreeBox Box)>();
        foreach (var (source, child) in node.Children)
        {
            targets.Add((source, Place(child, level + 1, childTop, layout)));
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
                layout.Lines.Add(new TreeLine(busX, y, x + layout.BoxWidth + TreeLayout.LevelGap, y));
        }

        return unit[0];
    }
}
