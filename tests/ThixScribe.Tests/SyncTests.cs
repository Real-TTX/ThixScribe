using System.Text.Json;
using ThixScribe.Core.Business;
using ThixScribe.Core.Infrastructure;
using ThixScribe.Core.Models;

namespace ThixScribe.Tests;

/// <summary>
/// The sync with MatCloud's general sync against <see cref="FakeCloud"/>: two computers (two data folders and computer names) that keep their
/// projects the same – manuscript, characters, timeline, board, writing days; new, changed, moved, deleted – a scene written on both at once
/// that keeps both texts, and the sign-in with a password and in the browser.
/// </summary>
public sealed class SyncTests : IDisposable
{
    private const string Server = "https://cloud.example.test";

    private readonly TestData _data = new();
    private readonly FakeCloud _cloud = new();
    private readonly Device _anna;
    private readonly Device _laptop;

    public SyncTests()
    {
        CloudClient.HandlerForTests = () => _cloud;
        _anna = new Device(Path.Combine(_data.Folder, "anna-pc"), "ANNA-PC");
        _laptop = new Device(Path.Combine(_data.Folder, "laptop"), "LAPTOP");
    }

    public void Dispose()
    {
        AppInfo.Pin(null);
        _data.Dispose();
    }

    [Fact]
    public async Task Two_computers_share_a_project_with_its_manuscript_world_timeline_and_board()
    {
        _anna.Use();
        var project = ProjectService.Create(new ProjectInput("Nebelküste", Author: "Anna", TargetWords: 50_000), ProjectTemplates.ThreeActs);
        var scene = ManuscriptService.ScenesInOrder(project.Id)[0];
        ManuscriptService.SaveText(scene.Id, "Der Nebel kam vom Meer.", scene.Text);
        var mara = ElementService.Create(project.Id, new ElementInput(ElementKind.Character, "Mara", "Protagonist/in", Fields: new Dictionary<string, string> { ["age"] = "29" }));
        ManuscriptService.UpdateDetails(scene.Id, new SceneDetails(scene.Title, SceneStatus.Draft, mara.Id, [mara.Id]));
        TimelineService.Create(project.Id, new TimelineEventInput("Ankunft", new DateTime(2025, 10, 3, 14, 0, 0), HasTime: true, ElementIds: [mara.Id], SceneIds: [scene.Id]));
        var card = BoardService.AddCard(project.Id, 100, 100, "Wer ist der Fremde?");
        var other = BoardService.AddCard(project.Id, 400, 100, "Mara");
        BoardService.Link(card.Id, other.Id, "kennt");
        await _anna.ConnectAsync();
        await _anna.SyncAsync();

        await _laptop.ConnectAsync();
        await _laptop.SyncAsync();
        var copy = Assert.Single(ProjectService.List());
        Assert.Equal("Nebelküste", copy.Title);
        var laptopScene = ManuscriptService.ScenesInOrder(project.Id)[0];
        Assert.Equal("Der Nebel kam vom Meer.", laptopScene.Text);
        Assert.Equal(5, laptopScene.WordCount);
        Assert.Equal(mara.Id, laptopScene.PovId);
        Assert.Equal("29", ElementService.Get(mara.Id)!.Field("age"));
        Assert.Single(TimelineService.List(project.Id));
        Assert.Single(BoardService.Links(project.Id));
        Assert.Equal(9, ManuscriptService.Outline(project.Id).Sum(chapter => chapter.Scenes.Count));

        // the laptop moves the scene into the second chapter and writes on; Anna sees both
        var second = ManuscriptService.Outline(project.Id)[1].Chapter;
        ManuscriptService.MoveScene(scene.Id, second.Id, 0);
        ManuscriptService.SaveText(scene.Id, "Der Nebel kam vom Meer. Und mit ihm der Fremde.", laptopScene.Text);
        await _laptop.SyncAsync();
        await _anna.SyncAsync();
        var annaScene = ManuscriptService.GetScene(scene.Id)!;
        Assert.Equal(second.Id, annaScene.ChapterId);
        Assert.Equal(10, annaScene.WordCount);

        // Anna deletes the character: the scene and the event forget it on the laptop too
        ElementService.Delete(mara.Id);
        await _anna.SyncAsync();
        await _laptop.SyncAsync();
        Assert.Null(ElementService.Get(mara.Id));
        Assert.Null(ManuscriptService.GetScene(scene.Id)!.PovId);
        Assert.Empty(TimelineService.List(project.Id)[0].ElementIds);

        // deleting the project travels with everything in it
        ProjectService.Delete(project.Id);
        await _laptop.SyncAsync();
        await _anna.SyncAsync();
        Assert.Empty(ProjectService.List());
        Assert.Empty(ManuscriptService.ScenesInOrder(project.Id));
    }

    [Fact]
    public async Task A_scene_written_on_two_computers_at_once_keeps_both_texts()
    {
        _anna.Use();
        var project = ProjectService.Create(new ProjectInput("Zwei Federn"));
        var scene = ManuscriptService.ScenesInOrder(project.Id)[0];
        await _anna.ConnectAsync();
        await _anna.SyncAsync();
        await _laptop.ConnectAsync();
        await _laptop.SyncAsync();

        // both write without the cloud in between – the laptop even later
        _anna.Use();
        ManuscriptService.SaveText(scene.Id, "Annas Fassung der Szene.", "");
        await _anna.SyncAsync();
        Assert.Equal("ANNA-PC", _cloud.Items[("scenes", scene.Id.ToString("D"))].Source);
        _laptop.Use();
        AppClock.Pin(DateTimeOffset.UtcNow.AddMinutes(5));
        ManuscriptService.SaveText(scene.Id, "Die Fassung vom Laptop, etwas länger.", "");
        AppClock.Pin(null);
        await _laptop.SyncAsync();

        var scenes = ManuscriptService.ScenesInOrder(project.Id);
        Assert.Equal(2, scenes.Count);
        Assert.Equal("Annas Fassung der Szene.", scenes[0].Text);
        Assert.Equal("Die Fassung vom Laptop, etwas länger.", scenes[1].Text);
        Assert.Contains("Konflikt LAPTOP", scenes[1].Title);

        await _anna.SyncAsync();
        Assert.Equal(2, ManuscriptService.ScenesInOrder(project.Id).Count);
        Assert.Equal("Annas Fassung der Szene.", ManuscriptService.GetScene(scene.Id)!.Text);
    }

    [Fact]
    public async Task The_words_of_today_add_up_over_all_computers()
    {
        _anna.Use();
        var project = ProjectService.Create(new ProjectInput("Tagesziel", DailyGoal: 100));
        var scene = ManuscriptService.ScenesInOrder(project.Id)[0];
        ManuscriptService.SaveText(scene.Id, "eins zwei drei vier fünf", "");
        await _anna.ConnectAsync();
        await _anna.SyncAsync();
        await _laptop.ConnectAsync();
        await _laptop.SyncAsync();
        var other = ManuscriptService.AddScene(scene.ChapterId);
        ManuscriptService.SaveText(other.Id, "sechs sieben acht", "");
        await _laptop.SyncAsync();
        await _anna.SyncAsync();

        Assert.Equal(8, GoalService.Today(project.Id));
        Assert.Equal(2, ScribeStore.Load<WritingDay>(project.Id).Count);
        Assert.Equal(8, ManuscriptService.WordCount(project.Id));
    }

    [Fact]
    public async Task The_items_in_the_cloud_are_the_records_as_json_in_their_collections()
    {
        _anna.Use();
        var project = ProjectService.Create(new ProjectInput("Sammlungen"));
        await _anna.ConnectAsync();
        await _anna.SyncAsync();
        var items = _cloud.Items.Values.ToList();
        Assert.Contains(items, item => item.Collection == "projects" && item.Key == project.Id.ToString("D"));
        var scene = Assert.Single(items, item => item.Collection == "scenes");
        using var json = JsonDocument.Parse(scene.Data!);
        Assert.Equal(project.Id.ToString("D"), json.RootElement.GetProperty("projectId").GetString());
        Assert.Equal("Idea", json.RootElement.GetProperty("status").GetString());
        Assert.False(json.RootElement.TryGetProperty("syncState", out _));
    }

    [Fact]
    public async Task Signing_in_in_the_browser_waits_for_the_code_to_be_confirmed()
    {
        _anna.Use();
        var codes = new List<string>();
        var opened = new List<string>();
        var task = SyncService.ConnectInBrowserAsync(Server, "ANNA-PC", start => codes.Add(start.Code), opened.Add);
        while (codes.Count == 0)
        {
            await Task.Delay(10);
        }

        _cloud.Approve(codes[0]);
        Assert.True(await task);
        Assert.True(SettingsService.Get().Cloud.IsConnected);
        Assert.Single(opened);
        await SyncService.DisconnectAsync();
        Assert.False(SettingsService.Get().Cloud.IsConnected);
    }

    [Fact]
    public async Task A_wrong_password_shows_at_its_field()
    {
        _anna.Use();
        var error = await Assert.ThrowsAsync<BusinessException>(() => SyncService.ConnectAsync(Server, FakeCloud.UserName, "falsch", "ANNA-PC"));
        Assert.Equal("Password", error.Field);
        AccessPolicy.UsePolicyReaderForTests(name => name == "DisableCloud");
        await Assert.ThrowsAsync<BusinessException>(() => SyncService.ConnectAsync(Server, FakeCloud.UserName, FakeCloud.Password, "ANNA-PC"));
    }

    /// <summary>One computer: its own data folder and name. <see cref="Use"/> switches the process over to it.</summary>
    private sealed class Device(string folder, string name)
    {
        public void Use()
        {
            SyncService.Stop();
            ScribeStore.Close();
            AppPaths.UseDirectoryForTests(folder);
            Directory.CreateDirectory(folder);
            SettingsStore.Reset();
            AppInfo.Pin("1.0.0", "release", 1, name);
        }

        public async Task ConnectAsync()
        {
            Use();
            await SyncService.ConnectAsync(Server, FakeCloud.UserName, FakeCloud.Password, name);
            SyncService.Stop(); // the tests sync step by step
        }

        public async Task SyncAsync()
        {
            Use();
            await SyncService.SyncOnceAsync();
        }
    }
}
