using System.Windows;
using Ahnentafel.App.Services;
using Ahnentafel.Core;

namespace Ahnentafel.App.Views.Dialogs;

public partial class MarriageWindow : Window
{
    private readonly AppState _state;
    private readonly long _personId;
    private readonly long _marriageId;
    private long _partnerId;

    private MarriageWindow(AppState state, long personId, Marriage marriage)
    {
        InitializeComponent();
        Owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);
        _state = state;
        _personId = personId;
        _marriageId = marriage.Id;
        _partnerId = marriage.Id == 0 ? 0 : marriage.PartnerOf(personId);
        PartnerBox.Text = state.NameOf(_partnerId);
        DateBox.Text = marriage.Date?.ToString() ?? "";
        PlaceBox.Text = marriage.Place;
        EndDateBox.Text = marriage.EndDate?.ToString() ?? "";
        EndReasonBox.Text = marriage.EndReason;
    }

    public static void Edit(AppState state, long personId, Marriage marriage) =>
        new MarriageWindow(state, personId, marriage).ShowDialog();

    private void OnPickPartner(object sender, RoutedEventArgs e)
    {
        if (PersonPickerWindow.PickOne(_state, "Ehepartner wählen", [_personId]) is not { } id) return;
        _partnerId = id;
        PartnerBox.Text = _state.NameOf(id);
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (_partnerId == 0)
        {
            Ui.Info("Bitte einen Partner wählen.");
            return;
        }
        if (!PartialDate.TryParse(DateBox.Text, out var date) || !PartialDate.TryParse(EndDateBox.Text, out var end))
        {
            Ui.Error("Datum bitte als JJJJ, MM.JJJJ oder TT.MM.JJJJ eingeben.");
            return;
        }

        var marriage = new Marriage
        {
            Id = _marriageId,
            Person1Id = _personId,
            Person2Id = _partnerId,
            Date = date,
            Place = PlaceBox.Text,
            EndDate = end,
            EndReason = EndReasonBox.Text,
        };
        if (_state.Run(() => _state.Archive.SaveMarriage(marriage))) DialogResult = true;
    }
}
