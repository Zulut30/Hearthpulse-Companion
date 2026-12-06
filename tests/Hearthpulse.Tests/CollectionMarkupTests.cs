using System.Text.RegularExpressions;

namespace Hearthpulse.Tests;

/// <summary>
/// The WPF and the Avalonia markup of the collection side by side (every user-facing feature goes into both UIs): the
/// same named parts, the same Loc keys and the same bound properties in the deck page and the shared templates, and
/// no view shows the split of copies by finish.
/// </summary>
public sealed partial class CollectionMarkupTests
{
    private static readonly (string Wpf, string Avalonia)[] Pairs =
    [
        ("src/Hearthpulse.App/Main/Decks/DeckDetailsView.xaml", "src/Hearthpulse.UI/Main/Decks/DeckDetailsView.axaml"),
        ("src/Hearthpulse.App/Main/CollectionResources.xaml", "src/Hearthpulse.UI/Main/CollectionResources.axaml"),
    ];

    private static string Read(string path) => File.ReadAllText(Path.Combine(RepoFiles.Root, path.Replace('/', Path.DirectorySeparatorChar)));

    [Fact]
    public void Both_markups_use_the_same_collection_texts()
    {
        foreach (var (wpf, avalonia) in Pairs)
        {
            var (w, a) = (LocKey().Matches(Read(wpf)).Select(m => m.Groups[1].Value).Order(StringComparer.Ordinal).ToList(),
                LocKey().Matches(Read(avalonia)).Select(m => m.Groups[1].Value).Order(StringComparer.Ordinal).ToList());
            Assert.Equal(w, a);
        }

        // Between them they show the missing cards' head and the block's title.
        var all = Pairs.SelectMany(p => LocKey().Matches(Read(p.Avalonia)).Select(m => m.Groups[1].Value)).ToHashSet(StringComparer.Ordinal);
        Assert.Superset(new HashSet<string>(StringComparer.Ordinal) { "Collection.Missing.Title", "Collection.Title" }, all);
    }

    [Fact]
    public void Both_markups_have_the_same_named_parts_bound_to_the_same_properties()
    {
        string[] names =
        [
            "DeckCollection", "DeckBuild", "DeckMissing", "DeckCollectionStatus",
        ];
        string[] bindings =
        [
            "{Binding Build}", "{Binding Build.Name}",
            "{Binding HasBuild", "{Binding Collection}", "{Binding Status}", "{Binding Glyph}", "{Binding Name}", "{Binding Opacity}",
            "{Binding Missing}", "{Binding Total", "{Binding Price}", "{Binding Note}", "{Binding Tip}",
        ];
        var wpf = string.Concat(Pairs.Select(p => Read(p.Wpf)));
        var avalonia = string.Concat(Pairs.Select(p => Read(p.Avalonia)));

        Assert.All(names, name => Assert.Contains($"x:Name=\"{name}\"", wpf, StringComparison.Ordinal));
        Assert.All(names, name => Assert.Contains($" Name=\"{name}\"", avalonia, StringComparison.Ordinal));
        Assert.All(bindings, binding => Assert.Contains(binding, wpf, StringComparison.Ordinal));
        Assert.All(bindings, binding => Assert.Contains(binding, avalonia, StringComparison.Ordinal));

        // The same three shared templates, under the same keys.
        foreach (var key in new[] { "DeckBuildLabel", "MissingCardTemplate", "DeckMissingList" })
        {
            Assert.Contains($"x:Key=\"{key}\"", Read(Pairs[1].Wpf), StringComparison.Ordinal);
            Assert.Contains($"x:Key=\"{key}\"", Read(Pairs[1].Avalonia), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void No_view_shows_the_split_of_copies_by_finish()
    {
        // The reader's plain/golden split is an assumption (docs/collection.md): the views bind none of it.
        foreach (var path in Pairs.SelectMany(p => new[] { p.Wpf, p.Avalonia }))
        {
            var text = Read(path);
            Assert.DoesNotContain("Golden", text, StringComparison.Ordinal);
            Assert.DoesNotContain("OwnedCopies", text, StringComparison.Ordinal);
        }

        foreach (var file in new[] { "src/Hearthpulse.Presentation/Main/CollectionRows.cs", "src/Hearthpulse.Presentation/Main/MainViewModel.Collection.cs" })
        {
            var code = Read(file);
            Assert.DoesNotMatch(Finish(), code);
        }
    }

    /// <summary>A read of one finish of <c>OwnedCopies</c> (its Total is the only number a view may use).</summary>
    [GeneratedRegex(@"\.(Normal|Golden|Other)\b", RegexOptions.CultureInvariant)]
    private static partial Regex Finish();

    [GeneratedRegex(@"\{i:Loc (Collection\.[A-Za-z.]+)\}", RegexOptions.CultureInvariant)]
    private static partial Regex LocKey();
}
