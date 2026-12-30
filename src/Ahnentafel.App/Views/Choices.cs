using Ahnentafel.Core;

namespace Ahnentafel.App.Views;

public sealed record Choice<T>(T Value, string Label);

public static class Choices
{
    public static IReadOnlyList<Choice<Gender>> Genders { get; } =
    [
        new(Gender.Unknown, "unbekannt"),
        new(Gender.Male, "männlich"),
        new(Gender.Female, "weiblich"),
        new(Gender.Diverse, "divers"),
    ];

    public static IReadOnlyList<Choice<Core.Tree.TreeDirection>> Directions { get; } =
    [
        new(Core.Tree.TreeDirection.Descendants, "Nachfahren"),
        new(Core.Tree.TreeDirection.Ancestors, "Vorfahren"),
        new(Core.Tree.TreeDirection.Both, "Beide"),
    ];

    public static IReadOnlyList<Choice<Core.Tree.PrintMode>> PrintModes { get; } =
    [
        new(Core.Tree.PrintMode.SinglePage, "auf eine Seite"),
        new(Core.Tree.PrintMode.MultiplePages, "auf mehrere Seiten"),
    ];
}
