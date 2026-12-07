using FmEditor.Core.Graphics;

namespace FmEditor.Core.Tests.Graphics;

public sealed class GraphicsIndexTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "fmeditor-gfx-" + Guid.NewGuid().ToString("N"));

    public GraphicsIndexTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string File(string relative, string content = "png")
    {
        var path = Path.Combine(_root, relative.Replace('\\', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path, content);
        return path;
    }

    private static string Config(params string[] records) =>
        "<record>\n\t<list id=\"maps\">\n" + string.Concat(records.Select(r => "\t\t" + r + "\n")) + "\t</list>\n</record>";

    [Fact]
    public void Finds_a_portrait_in_a_subfolder_of_the_config_like_the_game()
    {
        File(@"faces\config.xml", Config("""<record from="face_91185080" to="graphics/pictures/person/91185080/portrait"/>"""));
        var face = File(@"faces\sortitoutsi\faces\face_91185080.png");

        var index = GraphicsIndex.Build(_root, TestContext.Current.CancellationToken);

        Assert.Equal(face, index.FindPortrait(91185080));
        Assert.Equal(1, index.PortraitCount);
    }

    [Fact]
    public void Finds_a_club_logo_and_ignores_icons_and_other_kinds()
    {
        File(@"logos\Germany\Clubs\config.xml", Config(
            """<record from="TCM1_916" to="graphics/pictures/club/916/logo"/>""",
            """<record from="TCM1_916_icon" to="graphics/pictures/club/916/icon"/>""",
            """<record from="TCM1_N1" to="graphics/pictures/nation/1/logo"/>"""));
        var logo = File(@"logos\Germany\Clubs\TCM1_916.png");

        var index = GraphicsIndex.Build(_root, TestContext.Current.CancellationToken);

        Assert.Equal(logo, index.FindClubLogo(916));
        Assert.Equal(1, index.LogoCount);
        Assert.Null(index.FindPortrait(1));
    }

    [Fact]
    public void A_mapped_but_missing_file_or_unknown_id_gives_null()
    {
        File(@"faces\config.xml", Config("""<record from="face_5" to="graphics/pictures/person/5/portrait"/>"""));

        var index = GraphicsIndex.Build(_root, TestContext.Current.CancellationToken);

        Assert.Null(index.FindPortrait(5));
        Assert.Null(index.FindPortrait(2002175511)); // Regen ohne Bild
    }

    [Fact]
    public void The_first_pack_wins_when_two_packs_map_the_same_id()
    {
        File(@"a\config.xml", Config("""<record from="first" to="graphics/pictures/person/7/portrait"/>"""));
        File(@"b\config.xml", Config("""<record from="second" to="graphics/pictures/person/7/portrait"/>"""));
        var first = File(@"a\first.png");
        File(@"b\second.png");

        var index = GraphicsIndex.Build(_root, TestContext.Current.CancellationToken);

        Assert.Equal(first, index.FindPortrait(7));
    }

    [Fact]
    public void A_missing_folder_gives_an_empty_index()
    {
        var index = GraphicsIndex.Build(Path.Combine(_root, "gibt-es-nicht"), TestContext.Current.CancellationToken);

        Assert.Equal(0, index.PortraitCount + index.LogoCount);
    }

    [Fact]
    public void Finds_the_fm27_graphics_folder_under_documents()
    {
        var graphics = Path.Combine(_root, "Sports Interactive", "Football Manager 27", "graphics");
        Directory.CreateDirectory(graphics);

        Assert.Equal(graphics, GraphicsIndex.FindGraphicsFolder(_root));
        Assert.Null(GraphicsIndex.FindGraphicsFolder(Path.Combine(_root, "leer")));
    }
}
