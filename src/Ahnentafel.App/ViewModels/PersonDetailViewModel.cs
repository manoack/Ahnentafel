using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Media.Imaging;
using Ahnentafel.App.Services;
using Ahnentafel.App.Views.Dialogs;
using Ahnentafel.Core;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace Ahnentafel.App.ViewModels;

public sealed record PersonRow(long Id, string Name);

public sealed record MarriageRow(
    Marriage Marriage, long PartnerId, string Partner, string Date, string Place, string End);

public sealed record FileRow(StoredFile File, BitmapSource? Thumbnail, bool IsPortrait)
{
    public string Title => (IsPortrait ? "★ " : "") + File.DisplayTitle;
}

public sealed partial class PersonDetailViewModel(AppState state) : ObservableObject
{
    private static readonly HashSet<string> MasterFields =
    [
        nameof(FirstNames), nameof(CallName), nameof(LastName), nameof(BirthName), nameof(Gender),
        nameof(BirthDate), nameof(BirthPlace), nameof(DeathDate), nameof(DeathPlace),
        nameof(DeceasedDateUnknown), nameof(CauseOfDeath), nameof(Occupation), nameof(Comment),
    ];

    private bool _loading;

    [ObservableProperty] private long _personId;
    [ObservableProperty] private bool _isDirty;

    [ObservableProperty] private string _firstNames = "";
    [ObservableProperty] private string _callName = "";
    [ObservableProperty] private string _lastName = "";
    [ObservableProperty] private string _birthName = "";
    [ObservableProperty] private Gender _gender;
    [ObservableProperty] private string _birthDate = "";
    [ObservableProperty] private string _birthPlace = "";
    [ObservableProperty] private string _deathDate = "";
    [ObservableProperty] private string _deathPlace = "";
    [ObservableProperty] private bool _deceasedDateUnknown;
    [ObservableProperty] private string _causeOfDeath = "";
    [ObservableProperty] private string _occupation = "";
    [ObservableProperty] private string _comment = "";

    [ObservableProperty] private string _heading = "";
    [ObservableProperty] private BitmapSource? _portrait;
    [ObservableProperty] private string _fatherName = "";
    [ObservableProperty] private string _motherName = "";
    [ObservableProperty] private List<MarriageRow> _marriages = [];
    [ObservableProperty] private List<PersonRow> _children = [];
    [ObservableProperty] private List<Disease> _diseases = [];
    [ObservableProperty] private List<FileRow> _pictures = [];
    [ObservableProperty] private List<FileRow> _documents = [];

    public bool IsExisting => PersonId != 0;

    private Person? Current => state.Persons.GetValueOrDefault(PersonId);

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_loading && e.PropertyName is { } name && MasterFields.Contains(name))
            IsDirty = true;
    }

    partial void OnPersonIdChanged(long value) => OnPropertyChanged(nameof(IsExisting));

    public void Load(Person person)
    {
        PersonId = person.Id;
        LoadMasterData(person);
        LoadRelated();
    }

    private void LoadMasterData(Person person)
    {
        _loading = true;
        FirstNames = person.FirstNames;
        CallName = person.CallName;
        LastName = person.LastName;
        BirthName = person.BirthName;
        Gender = person.Gender;
        BirthDate = person.BirthDate?.ToString() ?? "";
        BirthPlace = person.BirthPlace;
        DeathDate = person.DeathDate?.ToString() ?? "";
        DeathPlace = person.DeathPlace;
        DeceasedDateUnknown = person.DeceasedDateUnknown;
        CauseOfDeath = person.CauseOfDeath;
        Occupation = person.Occupation;
        Comment = person.Comment;
        _loading = false;
        IsDirty = false;
    }

    /// <summary>Nach Datenänderungen; ungespeicherte Eingaben bleiben erhalten.</summary>
    public void Refresh()
    {
        if (!IsExisting || Current is not { } person) return;
        if (!IsDirty) LoadMasterData(person);
        LoadRelated();
    }

    private void LoadRelated()
    {
        var person = Current;
        Heading = person?.FullName ?? "Neue Person";
        Portrait = person is null ? null : Images.PortraitThumbnail(state, person, 240);
        FatherName = state.NameOf(person?.FatherId);
        MotherName = state.NameOf(person?.MotherId);

        Marriages = state.Marriages
            .Where(m => m.Involves(PersonId))
            .OrderBy(m => m.Date is null).ThenBy(m => m.Date).ThenBy(m => m.Id)
            .Select(m => new MarriageRow(m, m.PartnerOf(PersonId), state.NameOf(m.PartnerOf(PersonId)),
                m.Date?.ToString() ?? "", m.Place,
                string.Join(" – ", new[] { m.EndDate?.ToString(), m.EndReason }.Where(s => !string.IsNullOrEmpty(s)))))
            .ToList();

        Children = state.Persons.Values
            .Where(p => person is not null && (p.FatherId == PersonId || p.MotherId == PersonId))
            .OrderBy(p => p.BirthDate is null).ThenBy(p => p.BirthDate).ThenBy(p => p.Id)
            .Select(p => new PersonRow(p.Id, p.ListName))
            .ToList();

        Diseases = state.Diseases.Where(d => d.PersonId == PersonId)
            .OrderBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

        Pictures = FileRows(person, FileKind.Picture);
        Documents = FileRows(person, FileKind.Document);
    }

    private List<FileRow> FileRows(Person? person, FileKind kind) =>
        person is null
            ? []
            : state.Files.Where(f => f.PersonId == person.Id && f.Kind == kind)
                .OrderBy(f => f.Date is null).ThenBy(f => f.Date).ThenBy(f => f.Id)
                .Select(f => new FileRow(f,
                    kind == FileKind.Picture ? Images.Thumbnail(state.Archive.GetFilePath(person, f), 200) : null,
                    f.Id == person.PortraitFileId))
                .ToList();

    // Stammdaten

    [RelayCommand]
    private void Save() => TrySave();

    public bool TrySave()
    {
        if (!PartialDate.TryParse(BirthDate, out var birth) || !PartialDate.TryParse(DeathDate, out var death))
        {
            Ui.Error("Datum bitte als JJJJ, MM.JJJJ oder TT.MM.JJJJ eingeben.");
            return false;
        }

        var person = new Person
        {
            Id = PersonId,
            FirstNames = FirstNames,
            CallName = CallName,
            LastName = LastName,
            BirthName = BirthName,
            Gender = Gender,
            BirthDate = birth,
            BirthPlace = BirthPlace,
            DeathDate = death,
            DeathPlace = DeathPlace,
            DeceasedDateUnknown = death is null && DeceasedDateUnknown,
            CauseOfDeath = CauseOfDeath,
            Occupation = Occupation,
            Comment = Comment,
        };

        string? warning = null;
        if (!AppState.Try(() => warning = state.Archive.SavePerson(person))) return false;

        PersonId = person.Id;
        IsDirty = false;
        AppState.Try(state.Reload);
        if (warning is not null) Ui.Info(warning);
        return true;
    }

    [RelayCommand]
    private void Revert() => Load(Current ?? new Person());

    /// <returns>false, wenn der Benutzer abbricht.</returns>
    public bool ConfirmDiscard()
    {
        if (!IsDirty) return true;
        switch (Ui.YesNoCancel($"Änderungen an \"{Heading}\" speichern?"))
        {
            case System.Windows.MessageBoxResult.Yes:
                return TrySave();
            case System.Windows.MessageBoxResult.No:
                IsDirty = false;
                return true;
            default:
                return false;
        }
    }

    // Eltern, Ehen, Kinder

    [RelayCommand]
    private void SetFather() => PickParent(isFather: true);

    [RelayCommand]
    private void SetMother() => PickParent(isFather: false);

    private void PickParent(bool isFather)
    {
        if (Current is not { } person) return;
        var picked = PersonPickerWindow.PickOne(state, isFather ? "Vater wählen" : "Mutter wählen",
            [person.Id], isFather ? Gender.Male : Gender.Female);
        if (picked is not { } id) return;
        state.Run(() => state.Archive.SetParents(person.Id,
            isFather ? id : person.FatherId, isFather ? person.MotherId : id));
    }

    [RelayCommand]
    private void ClearFather()
    {
        if (Current is { } p) state.Run(() => state.Archive.SetParents(p.Id, null, p.MotherId));
    }

    [RelayCommand]
    private void ClearMother()
    {
        if (Current is { } p) state.Run(() => state.Archive.SetParents(p.Id, p.FatherId, null));
    }

    [RelayCommand]
    private void AddChild()
    {
        if (Current is not { } parent) return;
        var exclude = new[] { parent.Id }.Concat(Children.Select(c => c.Id)).ToList();
        if (PersonPickerWindow.PickOne(state, "Kind wählen", exclude) is not { } childId) return;

        bool isFather;
        if (parent.Gender is Gender.Male) isFather = true;
        else if (parent.Gender is Gender.Female) isFather = false;
        else
        {
            var answer = Ui.YesNoCancel($"{parent.FullName} als Vater eintragen?\n\nNein = als Mutter eintragen.");
            if (answer == System.Windows.MessageBoxResult.Cancel) return;
            isFather = answer == System.Windows.MessageBoxResult.Yes;
        }

        var child = state.Persons[childId];
        var occupied = isFather ? child.FatherId : child.MotherId;
        if (occupied is not null && !Ui.Confirm(
                $"{child.FullName} hat bereits {(isFather ? "einen Vater" : "eine Mutter")}: " +
                $"{state.NameOf(occupied)}.\n\nErsetzen?"))
            return;

        state.Run(() => state.Archive.SetParents(child.Id,
            isFather ? parent.Id : child.FatherId, isFather ? child.MotherId : parent.Id));
    }

    [RelayCommand]
    private void RemoveChild(PersonRow? row)
    {
        if (row is null || !state.Persons.TryGetValue(row.Id, out var child)) return;
        if (!Ui.Confirm($"Zuordnung von {row.Name} als Kind entfernen? Die Person bleibt erhalten.")) return;
        state.Run(() => state.Archive.SetParents(child.Id,
            child.FatherId == PersonId ? null : child.FatherId,
            child.MotherId == PersonId ? null : child.MotherId));
    }

    [RelayCommand]
    private void OpenRelated(object? target)
    {
        var id = target switch
        {
            PersonRow row => row.Id,
            MarriageRow row => row.PartnerId,
            "father" => Current?.FatherId,
            "mother" => Current?.MotherId,
            _ => null,
        };
        if (id is { } value) state.OpenPerson(value);
    }

    [RelayCommand]
    private void AddMarriage()
    {
        if (IsExisting) MarriageWindow.Edit(state, PersonId, new Marriage { Person1Id = PersonId });
    }

    [RelayCommand]
    private void EditMarriage(MarriageRow? row)
    {
        if (row is not null) MarriageWindow.Edit(state, PersonId, row.Marriage);
    }

    [RelayCommand]
    private void DeleteMarriage(MarriageRow? row)
    {
        if (row is not null && Ui.Confirm($"Ehe mit {row.Partner} löschen?"))
            state.Run(() => state.Archive.DeleteMarriage(row.Marriage.Id));
    }

    // Krankheiten

    [RelayCommand]
    private void AddDisease()
    {
        if (IsExisting) DiseaseWindow.Edit(state, new Disease { PersonId = PersonId });
    }

    [RelayCommand]
    private void EditDisease(Disease? disease)
    {
        if (disease is not null) DiseaseWindow.Edit(state, disease);
    }

    [RelayCommand]
    private void DeleteDisease(Disease? disease)
    {
        if (disease is not null && Ui.Confirm($"Eintrag \"{disease.Name}\" löschen?"))
            state.Run(() => state.Archive.DeleteDisease(disease.Id));
    }

    // Bilder und Unterlagen

    [RelayCommand]
    private void AddFiles(FileKind kind)
    {
        if (!IsExisting) return;
        var dialog = new OpenFileDialog
        {
            Multiselect = true,
            Title = kind == FileKind.Picture ? "Bilder hinzufügen" : "Unterlagen hinzufügen",
            Filter = kind == FileKind.Picture
                ? "Bilder|*.jpg;*.jpeg;*.png;*.gif;*.bmp;*.tif;*.tiff;*.webp;*.heic|Alle Dateien|*.*"
                : "Alle Dateien|*.*",
        };
        if (dialog.ShowDialog() == true) Import(kind, dialog.FileNames);
    }

    public void Import(FileKind kind, IEnumerable<string> paths)
    {
        if (!IsExisting) return;
        var personId = PersonId;
        foreach (var path in paths.Where(File.Exists))
        {
            var file = new StoredFile { PersonId = personId, Kind = kind };
            // Dokumente brauchen eine Bezeichnung, Bilder werden ohne Rückfrage übernommen.
            if (kind == FileKind.Document)
            {
                file.Title = Path.GetFileNameWithoutExtension(path);
                if (!FileEditWindow.Edit(state, file, Path.GetFileName(path))) continue;
            }
            if (!AppState.Try(() => state.Archive.AddFile(path, file))) break;
        }
        AppState.Try(state.Reload);
    }

    private string? PathOf(FileRow? row) =>
        row is not null && Current is { } person ? state.Archive.GetFilePath(person, row.File) : null;

    [RelayCommand]
    private void OpenFile(FileRow? row)
    {
        if (PathOf(row) is { } path) FileActions.Open(path);
    }

    [RelayCommand]
    private void ShowFile(FileRow? row)
    {
        if (PathOf(row) is { } path) FileActions.ShowInExplorer(path);
    }

    [RelayCommand]
    private void OpenFolder()
    {
        if (Current is { } person) FileActions.Open(state.Archive.PersonDirectory(person.FolderName));
    }

    [RelayCommand]
    private void EditFile(FileRow? row)
    {
        if (row is null) return;
        if (FileEditWindow.Edit(state, row.File, row.File.FileName))
            state.Run(() => state.Archive.UpdateFile(row.File));
    }

    [RelayCommand]
    private void DeleteFile(FileRow? row)
    {
        if (row is not null &&
            WindowsRemover.ConfirmRemoval($"\"{row.File.DisplayTitle}\"", state.Archive.DataPath))
            state.Run(() => state.Archive.DeleteFile(row.File));
    }

    [RelayCommand]
    private void CopyFile(FileRow? row)
    {
        if (row is null) return;
        var targets = PersonPickerWindow.PickMany(state, "Kopie übernehmen für …", [PersonId]);
        if (targets.Count == 0) return;
        var copied = state.Run(() =>
        {
            foreach (var target in targets) state.Archive.CopyFileToPerson(row.File, target);
        });
        if (copied) Ui.Info($"Für {targets.Count} Person(en) kopiert.");
    }

    [RelayCommand]
    private void TogglePortrait(FileRow? row)
    {
        if (row is not null)
            state.Run(() => state.Archive.SetPortrait(PersonId, row.IsPortrait ? null : row.File.Id));
    }
}

public static class FileActions
{
    public static void Open(string path) => Start(new ProcessStartInfo(path) { UseShellExecute = true });

    public static void ShowInExplorer(string path) =>
        Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\""));

    private static void Start(ProcessStartInfo info)
    {
        try
        {
            Process.Start(info);
        }
        catch (Win32Exception e)
        {
            Ui.Error($"Die Datei kann nicht geöffnet werden: {e.Message}");
        }
    }
}
