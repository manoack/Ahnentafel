using Ahnentafel.Core;
using Ahnentafel.Core.Tree;

namespace Ahnentafel.Core.Tests;

internal sealed class DeletingRemover : IRemover
{
    public void Remove(string path)
    {
        if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        else File.Delete(path);
    }
}

public abstract class ArchiveTestBase : IDisposable
{
    protected readonly string Root = Path.Combine(Path.GetTempPath(), "ahnentafel-test-" + Guid.NewGuid().ToString("N"));
    protected readonly string DataPath;
    protected readonly FamilyArchive Archive;

    protected ArchiveTestBase()
    {
        DataPath = Path.Combine(Root, "Daten");
        Archive = new FamilyArchive(DataPath, new DeletingRemover());
    }

    protected Person Add(string first, string last = "Muster", Gender gender = Gender.Unknown, string? born = null)
    {
        PartialDate.TryParse(born, out var date);
        var person = new Person { FirstNames = first, LastName = last, Gender = gender, BirthDate = date };
        Archive.SavePerson(person);
        return person;
    }

    protected string SourceFile(string name, string content = "Inhalt")
    {
        var path = Path.Combine(Root, name);
        File.WriteAllText(path, content);
        return path;
    }

    public void Dispose()
    {
        if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true);
    }
}

public class PartialDateTests
{
    [Theory]
    [InlineData("1850", "1850", "1850")]
    [InlineData("3.1850", "03.1850", "1850-03")]
    [InlineData("1.3.1850", "01.03.1850", "1850-03-01")]
    public void Parses_complete_and_partial_dates(string input, string display, string storage)
    {
        Assert.True(PartialDate.TryParse(input, out var date));
        Assert.Equal(display, date.ToString());
        Assert.Equal(storage, date!.Value.ToStorage());
        Assert.Equal(date, PartialDate.FromStorage(storage));
    }

    [Theory]
    [InlineData("31.02.1900")]
    [InlineData("13.1900")]
    [InlineData("85")]
    [InlineData("ca. 1850")]
    [InlineData("1.1.1.1900")]
    public void Rejects_invalid_input(string input) => Assert.False(PartialDate.TryParse(input, out _));
}

public class ArchiveTests : ArchiveTestBase
{
    [Fact]
    public void Person_round_trips_and_folder_follows_the_name()
    {
        var person = Add("Max Moritz", "Mustermann", born: "05.1900");
        Assert.Equal("Mustermann_Max_0001", person.FolderName);
        var source = SourceFile("urkunde.txt");
        var file = Archive.AddFile(source, new StoredFile
        {
            PersonId = person.Id, Kind = FileKind.Document, Title = "Urkunde", Tags = ["Standesamt"],
        });

        person.LastName = "Beispiel";
        Assert.Null(Archive.SavePerson(person));

        var loaded = Archive.GetPerson(person.Id);
        Assert.Equal("Beispiel_Max_0001", loaded.FolderName);
        Assert.Equal(new PartialDate(1900, 5), loaded.BirthDate);
        Assert.True(File.Exists(Archive.GetFilePath(loaded, file)));
        Assert.True(File.Exists(source));
        Assert.Equal(["Standesamt"], Assert.Single(Archive.LoadFiles()).Tags);
    }

    [Fact]
    public void Nameless_person_and_untitled_document_are_rejected()
    {
        Assert.Throws<ArchiveException>(() => Archive.SavePerson(new Person()));

        var person = Add("Eva");
        var source = SourceFile("foto.jpg");
        Assert.Throws<ArchiveException>(() => Archive.AddFile(source,
            new StoredFile { PersonId = person.Id, Kind = FileKind.Document }));
        Archive.AddFile(source, new StoredFile { PersonId = person.Id, Kind = FileKind.Picture });
    }

    [Fact]
    public void Saving_master_data_keeps_parents_and_portrait()
    {
        var father = Add("Karl");
        var child = Add("Kind");
        var stale = child.Clone();
        var picture = Archive.AddFile(SourceFile("p.jpg"), new StoredFile { PersonId = child.Id, Kind = FileKind.Picture });
        Archive.SetParents(child.Id, father.Id, null);
        Archive.SetPortrait(child.Id, picture.Id);

        Archive.SavePerson(stale);

        var loaded = Archive.GetPerson(child.Id);
        Assert.Equal(father.Id, loaded.FatherId);
        Assert.Equal(picture.Id, loaded.PortraitFileId);
    }

    [Fact]
    public void Nobody_can_become_their_own_ancestor()
    {
        var grandfather = Add("Opa");
        var father = Add("Papa");
        var child = Add("Kind");
        Archive.SetParents(father.Id, grandfather.Id, null);
        Archive.SetParents(child.Id, father.Id, null);

        Assert.Throws<ArchiveException>(() => Archive.SetParents(grandfather.Id, child.Id, null));
        Assert.Throws<ArchiveException>(() => Archive.SetParents(child.Id, child.Id, null));
    }

    [Fact]
    public void Deleting_a_person_removes_folder_and_relations()
    {
        var father = Add("Karl");
        var mother = Add("Anna");
        var child = Add("Kind");
        Archive.SetParents(child.Id, father.Id, mother.Id);
        Archive.SaveMarriage(new Marriage { Person1Id = father.Id, Person2Id = mother.Id });
        Archive.SaveDisease(new Disease { PersonId = father.Id, Name = "Asthma" });

        Archive.DeletePerson(father.Id);

        Assert.False(Directory.Exists(Archive.PersonDirectory(father.FolderName)));
        Assert.Null(Archive.GetPerson(child.Id).FatherId);
        Assert.Equal(mother.Id, Archive.GetPerson(child.Id).MotherId);
        Assert.Empty(Archive.LoadMarriages());
        Assert.Empty(Archive.LoadDiseases());
    }

    [Fact]
    public void Copies_for_other_persons_are_independent()
    {
        var a = Add("Karl");
        var b = Add("Anna");
        var original = Archive.AddFile(SourceFile("heirat.pdf"), new StoredFile
        {
            PersonId = a.Id, Kind = FileKind.Document, Title = "Heiratsurkunde", Tags = ["Ehe"],
        });
        var copy = Archive.CopyFileToPerson(original, b.Id);

        Archive.DeleteFile(original);

        Assert.True(File.Exists(Archive.GetFilePath(b, copy)));
        var remaining = Assert.Single(Archive.LoadFiles());
        Assert.Equal((b.Id, "Heiratsurkunde", "Ehe"), (remaining.PersonId, remaining.Title, remaining.TagText));
    }

    [Fact]
    public void Same_file_name_does_not_overwrite()
    {
        var person = Add("Karl");
        var source = SourceFile("scan.pdf");
        var data = () => new StoredFile { PersonId = person.Id, Kind = FileKind.Document, Title = "Scan" };

        Assert.Equal("scan.pdf", Archive.AddFile(source, data()).FileName);
        Assert.Equal("scan (2).pdf", Archive.AddFile(source, data()).FileName);
    }

    [Fact]
    public void Backup_can_be_restored_and_previous_data_is_kept()
    {
        var person = Add("Karl");
        var file = Archive.AddFile(SourceFile("a.txt"), new StoredFile
        {
            PersonId = person.Id, Kind = FileKind.Document, Title = "A",
        });
        var zip = Path.Combine(Root, "sicherung.zip");
        BackupService.CreateBackup(Archive, zip);
        Archive.DeletePerson(person.Id);
        Add("Spaeter");

        var previous = BackupService.Restore(DataPath, zip, new DateTime(2026, 12, 30, 10, 0, 0));

        Assert.Equal("Karl", Assert.Single(Archive.LoadPersons()).FirstNames);
        Assert.True(File.Exists(Archive.GetFilePath(Archive.GetPerson(person.Id), file)));
        var old = new FamilyArchive(previous, new DeletingRemover());
        Assert.Equal("Spaeter", Assert.Single(old.LoadPersons()).FirstNames);
    }

    [Fact]
    public void Foreign_zip_is_rejected_and_data_stays()
    {
        Add("Karl");
        var zip = Path.Combine(Root, "fremd.zip");
        File.WriteAllText(zip, "kein zip");

        Assert.Throws<ArchiveException>(() => BackupService.Restore(DataPath, zip, DateTime.Now));
        Assert.Single(Archive.LoadPersons());
    }
}

public class ReportTests
{
    [Fact]
    public void Anniversaries_cover_only_living_persons_and_existing_marriages()
    {
        Person P(long id, int month, int day, bool dead = false) => new()
        {
            Id = id, FirstNames = "P" + id, BirthDate = new PartialDate(1980, month, day),
            DeceasedDateUnknown = dead,
        };
        var persons = new[] { P(1, 1, 5), P(2, 6, 1), P(3, 1, 2, dead: true) };
        var marriages = new[]
        {
            new Marriage { Person1Id = 1, Person2Id = 2, Date = new PartialDate(2000, 12, 31) },
            new Marriage { Person1Id = 1, Person2Id = 2, Date = new PartialDate(1999, 12, 31), EndReason = "Scheidung" },
        };

        var result = Reports.Anniversaries(persons, marriages, new DateOnly(2026, 12, 30), 30);

        Assert.Equal(["Hochzeitstag:1:26", "Geburtstag:6:47"],
            result.Select(a => $"{a.Occasion}:{a.DaysUntil}:{a.Years}"));
    }

    [Fact]
    public void Ancestor_diseases_name_the_relationship()
    {
        var persons = new[]
        {
            new Person { Id = 1, FatherId = 2 },
            new Person { Id = 2, MotherId = 3 },
            new Person { Id = 3 },
        };
        var diseases = new[]
        {
            new Disease { PersonId = 1, Name = "Eigene" },
            new Disease { PersonId = 3, Name = "Asthma" },
        };

        var result = Assert.Single(Reports.AncestorDiseases(1, persons, diseases));

        Assert.Equal("Großmutter väterlicherseits", result.Relation);
        Assert.Equal("Urgroßvater mütterlicherseits", Reports.RelationName("MVV"));
    }

    [Fact]
    public void File_search_requires_all_tags()
    {
        var files = new[]
        {
            new StoredFile { Id = 1, Kind = FileKind.Document, Title = "Geburtsurkunde", Tags = ["Urkunde", "Amt"] },
            new StoredFile { Id = 2, Kind = FileKind.Document, Title = "Zeugnis", Tags = ["Urkunde"] },
            new StoredFile { Id = 3, Kind = FileKind.Picture, FileName = "amt.jpg", Tags = ["Urkunde", "Amt"] },
        };

        Assert.Equal([1L], Reports.SearchFiles(files, ["urkunde", "Amt"], "", false).Select(f => f.Id));
        Assert.Equal([1L, 3L], Reports.SearchFiles(files, ["Amt"], null, true).Select(f => f.Id));
    }
}

public class TreeTests : ArchiveTestBase
{
    private TreeLayout Build(long root, TreeDirection direction, int levels) =>
        TreeBuilder.Build(root, direction, levels, Archive.LoadPersons(), Archive.LoadMarriages());

    private (Person Top, Person Wife, Person Child, Person Grandchild) Family()
    {
        var top = Add("Top", gender: Gender.Male);
        var wife = Add("Frau", gender: Gender.Female);
        var child = Add("Kind", gender: Gender.Female);
        var other = Add("Unverheiratet", gender: Gender.Male);
        var grandchild = Add("Enkel");
        Archive.SaveMarriage(new Marriage { Person1Id = top.Id, Person2Id = wife.Id });
        Archive.SetParents(child.Id, top.Id, wife.Id);
        Archive.SetParents(grandchild.Id, other.Id, child.Id);
        return (top, wife, child, grandchild);
    }

    [Fact]
    public void Descendants_show_spouses_but_no_unmarried_partners()
    {
        var f = Family();

        var all = Build(f.Top.Id, TreeDirection.Descendants, 3);
        Assert.Equal([f.Top.Id, f.Wife.Id, f.Child.Id, f.Grandchild.Id], all.Boxes.Select(b => b.PersonId).Order());
        Assert.True(all.Boxes.Single(b => b.PersonId == f.Wife.Id).IsSpouse);

        var two = Build(f.Top.Id, TreeDirection.Descendants, 2);
        Assert.DoesNotContain(two.Boxes, b => b.PersonId == f.Grandchild.Id);
    }

    [Fact]
    public void Ancestors_go_to_the_right()
    {
        var f = Family();

        var layout = Build(f.Grandchild.Id, TreeDirection.Ancestors, 3);

        double X(long id) => layout.Boxes.Single(b => b.PersonId == id).Bounds.X;
        Assert.True(X(f.Grandchild.Id) < X(f.Child.Id));
        Assert.True(X(f.Child.Id) < X(f.Top.Id));
        Assert.Equal(5, layout.Boxes.Count);
    }

    [Fact]
    public void Marriage_between_relatives_is_marked_and_boxes_never_overlap()
    {
        var top = Add("Top");
        var son = Add("Sohn");
        var daughter = Add("Tochter");
        var cousinA = Add("A");
        var cousinB = Add("B");
        var shared = Add("Gemeinsam");
        Archive.SetParents(son.Id, top.Id, null);
        Archive.SetParents(daughter.Id, top.Id, null);
        Archive.SetParents(cousinA.Id, son.Id, null);
        Archive.SetParents(cousinB.Id, null, daughter.Id);
        Archive.SaveMarriage(new Marriage { Person1Id = cousinA.Id, Person2Id = cousinB.Id });
        Archive.SetParents(shared.Id, cousinA.Id, cousinB.Id);

        var layout = Build(top.Id, TreeDirection.Descendants, 5);

        Assert.All(layout.Boxes.Where(b => b.PersonId == cousinA.Id), b => Assert.True(b.IsRepeated));
        foreach (var a in layout.Boxes)
            Assert.DoesNotContain(layout.Boxes, b => b != a && a.Bounds.Intersects(b.Bounds));
    }

    [Fact]
    public void Both_directions_show_ancestors_left_descendants_right_and_siblings_without_their_partners()
    {
        var father = Add("Vater", gender: Gender.Male);
        var mother = Add("Mutter", gender: Gender.Female);
        var older = Add("Älter", born: "1970");
        var root = Add("Ich", born: "1972");
        var younger = Add("Jünger", born: "1974");
        var paternalHalf = Add("HalbV", born: "1980");
        var maternalHalf = Add("HalbM", born: "1960");
        var otherWoman = Add("Andere", gender: Gender.Female);
        var otherMan = Add("Anderer", gender: Gender.Male);
        var partner = Add("Schwager");
        var child = Add("Kind");
        foreach (var p in new[] { older, root, younger }) Archive.SetParents(p.Id, father.Id, mother.Id);
        Archive.SetParents(paternalHalf.Id, father.Id, otherWoman.Id);
        Archive.SetParents(maternalHalf.Id, otherMan.Id, mother.Id);
        Archive.SaveMarriage(new Marriage { Person1Id = older.Id, Person2Id = partner.Id });
        Archive.SetParents(child.Id, root.Id, null);

        var layout = TreeBuilder.BuildBoth(root.Id, 2, 2, Archive.LoadPersons(), Archive.LoadMarriages());

        TreeBox Box(Person p) => layout.Boxes.Single(b => b.PersonId == p.Id);
        Assert.Equal(8, layout.Boxes.Count);
        Assert.True(Box(father).Bounds.Right < Box(root).Bounds.X);
        Assert.True(Box(child).Bounds.X > Box(root).Bounds.Right);
        Assert.Equal(
            new[] { paternalHalf, older, root, younger, maternalHalf }.Select(p => p.Id),
            layout.Boxes.Where(b => b.Bounds.X == Box(root).Bounds.X).OrderBy(b => b.Bounds.Y).Select(b => b.PersonId));

        // Ein Halbgeschwisterkind hängt nur am gemeinsamen Elternteil.
        double MiddleY(Person p) => Box(p).Bounds.Y + Box(p).Bounds.Height / 2;
        var halfBus = layout.Lines.Single(l =>
            l.Y1 == MiddleY(paternalHalf) && l.Y2 == MiddleY(paternalHalf) && l.X2 == Box(root).Bounds.X).X1;
        var trunk = layout.Lines.Single(l => l.X1 == halfBus && l.X2 == halfBus && l.Y1 == MiddleY(paternalHalf));
        Assert.Equal(MiddleY(father), trunk.Y2);
    }

    [Fact]
    public void Siblings_without_displayed_parents_stay_connected_and_inside_the_pages()
    {
        var father = Add("Vater");
        var root = Add("Ich", born: "1970");
        var sibling = Add("Geschwister", born: "1980");
        Archive.SetParents(root.Id, father.Id, null);
        Archive.SetParents(sibling.Id, father.Id, null);

        var layout = TreeBuilder.BuildBoth(root.Id, 1, 1, Archive.LoadPersons(), Archive.LoadMarriages());

        Assert.Equal([root.Id, sibling.Id], layout.Boxes.Select(b => b.PersonId).Order());
        Assert.NotEmpty(layout.Lines);
        Assert.All(layout.Lines, l => Assert.True(Math.Min(l.X1, l.X2) >= 0));
        var page = Assert.Single(TreePaginator.Paginate(layout, 1000, 700));
        Assert.All(layout.Boxes, b => Assert.True(b.Bounds.Right <= page.Area.Right));
    }

    [Theory]
    [InlineData("Schmidt", "Anna Noack (geb. Schmidt)")]
    [InlineData("noack", "Anna Noack")]
    [InlineData("", "Anna Noack")]
    public void Birth_name_is_shown_when_it_differs(string birthName, string expected) =>
        Assert.Equal(expected,
            new Person { FirstNames = "Anna", LastName = "Noack", BirthName = birthName }.FullName);

    [Theory]
    [InlineData("Anna Maria", "maria", "Maria")]
    [InlineData("Hans-Peter Karl", "Peter", "Peter")]
    [InlineData("Johannes", "Hannes", "hannes")]
    [InlineData("Annabell Anna", "Anna", "Anna")]
    [InlineData("Anna Maria", "Ria Sophie", "")]
    [InlineData("Anna Maria", "", "")]
    public void Call_name_is_located_within_first_names(string firstNames, string callName, string expected)
    {
        var (start, length) = new Person { FirstNames = firstNames, CallName = callName }.CallNameInFirstNames;

        Assert.Equal(expected, firstNames.Substring(start, length));
        if (firstNames == "Annabell Anna") Assert.Equal(9, start);
    }

    private sealed class TextRecorder : ITreeCanvas
    {
        public List<(string Text, string Bold)> Texts { get; } = [];
        public void DrawText(string text, double x, double y, double maxWidth, double fontSize,
            int boldStart, int boldLength) => Texts.Add((text, text.Substring(boldStart, boldLength)));
        public void DrawBox(LayoutRect bounds, bool isRoot, bool isSpouse, bool isRepeated) { }
        public void DrawLine(double x1, double y1, double x2, double y2) { }
        public void DrawImage(long personId, Portrait portrait, LayoutRect bounds) { }
    }

    [Fact]
    public void Box_shows_birth_name_below_first_names_bold_call_name_and_places()
    {
        var person = Add("Anna Maria", "Noack", born: "12.03.1975");
        person.CallName = "Maria";
        person.BirthName = "Schmidt";
        person.BirthPlace = "Berlin";
        person.DeathPlace = "Hamburg";
        Archive.SavePerson(person);
        var recorder = new TextRecorder();

        TreeRenderer.Draw(Build(person.Id, TreeDirection.Descendants, 1),
            Archive.LoadPersons().ToDictionary(p => p.Id), _ => null, recorder);

        Assert.Equal(
            [("Anna Maria", "Maria"), ("(geb. Schmidt)", ""), ("Noack", ""),
             ("* 12.03.1975 Berlin", ""), ("† Hamburg", "")],
            recorder.Texts);
    }

    [Theory]
    [InlineData(TreeDirection.Descendants)]
    [InlineData(TreeDirection.Both)]
    public void Boxes_widen_only_when_a_text_needs_it(TreeDirection direction)
    {
        var root = Add("Ich", born: "1970");
        var child = Add("Kind", born: "2000");
        Archive.SetParents(child.Id, root.Id, null);
        Assert.Equal(TreeLayout.MinBoxWidth, Build(root.Id, direction, 2).BoxWidth);

        child.BirthPlace = "Neustadt an der Weinstraße, Ortsteil Haardt";
        Archive.SavePerson(child);
        var layout = Build(root.Id, direction, 2);

        Assert.InRange(layout.BoxWidth, TreeLayout.MinBoxWidth + 1, TreeLayout.MaxBoxWidth);
        Assert.All(layout.Boxes, b => Assert.Equal(layout.BoxWidth, b.Bounds.Width));
        var columns = layout.Boxes.Select(b => b.Bounds.X).Order().ToList();
        Assert.Equal(layout.BoxWidth + TreeLayout.LevelGap, columns[1] - columns[0]);
    }

    [Fact]
    public void Pages_do_not_cut_boxes_and_contain_every_person()
    {
        var top = Add("Top");
        for (var i = 0; i < 20; i++) Archive.SetParents(Add("Kind" + i).Id, top.Id, null);
        var layout = Build(top.Id, TreeDirection.Descendants, 2);

        var pages = TreePaginator.Paginate(layout, 300, 400);

        Assert.True(pages.Count > 2);
        Assert.All(layout.Boxes, box => Assert.Single(pages, p =>
            box.Bounds.X >= p.Area.X && box.Bounds.Right <= p.Area.Right &&
            box.Bounds.Y >= p.Area.Y && box.Bounds.Bottom <= p.Area.Bottom));
    }

    [Theory]
    [InlineData(PrintMode.SinglePage)]
    [InlineData(PrintMode.MultiplePages)]
    public void Pdf_is_written_with_umlauts_and_portrait(PrintMode mode)
    {
        var person = Add("Jürgen", "Weiß", born: "1900");
        var path = Path.Combine(Root, "baum.pdf");
        var jpeg = Convert.FromBase64String(
            "/9j/4AAQSkZJRgABAQEAYABgAAD/2wBDAAgGBgcGBQgHBwcJCQgKDBQNDAsLDBkSEw8UHRofHh0aHBwgJC4nICIsIxwcKDcpLDAxNDQ0Hyc5PTgyPC4zNDL/wAALCAABAAEBAREA/8QAHwAAAQUBAQEBAQEAAAAAAAAAAAECAwQFBgcICQoL/8QAtRAAAgEDAwIEAwUFBAQAAAF9AQIDAAQRBRIhMUEGE1FhByJxFDKBkaEII0KxwRVS0fAkM2JyggkKFhcYGRolJicoKSo0NTY3ODk6Q0RFRkdISUpTVFVWV1hZWmNkZWZnaGlqc3R1dnd4eXqDhIWGh4iJipKTlJWWl5iZmqKjpKWmp6ipqrKztLW2t7i5usLDxMXGx8jJytLT1NXW19jZ2uHi4+Tl5ufo6erx8vP09fb3+Pn6/9oACAEBAAA/APn+v//Z");

        TreePdfExporter.Export(path, Build(person.Id, TreeDirection.Descendants, 2),
            Archive.LoadPersons().ToDictionary(p => p.Id), _ => new Portrait(jpeg, 1, 1), mode, "Stammbaum");

        Assert.Equal("%PDF"u8.ToArray(), File.ReadAllBytes(path).Take(4).ToArray());
    }
}
