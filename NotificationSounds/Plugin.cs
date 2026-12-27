using AddOnsMenuEntry;
using ChaosGate;

namespace NotificationSounds;

public sealed class Config
{
    public bool PartyOn { get; set; } = true;
    public bool TellOn { get; set; } = true;
    public bool CardOn { get; set; } = true;
}

public sealed class Plugin : IChaosPlugin
{
    private enum Kind { Party, Tell, Card }
    private static readonly string[] Names = { "Party invites", "Tells", "Card requests" };
    private static readonly int[] Numbers = { 15, 3, 2 };    // the game's own sound for each, picked by Izik

    private PluginContext _ctx = null!;
    private Config _config = new();
    private Game? _game;
    private SocialMenu? _menu;
    private AddOnsEntry? _entry;
    private double _next, _nextFind, _time;
    private int _tries, _tells;
    private bool _primed, _counting, _listed;
    private readonly double[] _last = { -10, -10, -10 };
    private readonly HashSet<Guid> _party = new(), _card = new();
    private readonly Dictionary<Guid, double> _seenParty = new(), _seenCard = new();

    public bool HasSettings => true;

    public void Initialize(PluginContext context)
    {
        _ctx = context;
        _config = _ctx.LoadConfig<Config>() ?? new Config();
        Directory.CreateDirectory(_ctx.ConfigDirectory);
        _entry = new AddOnsEntry("NotificationSounds", "Notification Sounds", () => Enumerable.Range(0, 3).Select(i => $"{Names[i]}\t{AddOnsEntry.OnOff(On((Kind)i))}").ToArray(),
            (row, _) => { if (row is >= 0 and < 3) Set((Kind)row, !On((Kind)row)); });
        _ctx.Update += OnUpdate;
    }

    public void Dispose()
    {
        _entry?.Dispose();
        _ctx.Update -= OnUpdate;
        _menu?.Dispose();
        _game?.Dispose();
    }

    private void OnUpdate()
    {
        var now = _ctx.Game.Time;
        if (now < _next) return;
        _next = now + 0.25;
        if (!_ctx.Memory.Available) return;
        if (_game == null) { _game = new Game(_ctx.Memory); }
        if (!_game.AllFound && _tries < 6 && now >= _nextFind)
        {
            _nextFind = now + 5;
            _tries++;
            _game.Find();
            if (!_counting && _game.TellsFound) { _tells = _game.Tells; _counting = true; }
            if (_game.AllFound || _tries == 6)
            {
                _ctx.Log.Info(Status());
                if (!_game.AllFound) _ctx.Notify("Notification Sounds", Status(), NotifyKind.Error);
            }
        }

        if (_menu == null)
        {
            _menu = new SocialMenu();
            var result = _menu.Add(_ctx.Memory);
            for (var i = 0; _menu.Added && i < 3; i++) _menu[i + 1] = On((Kind)i);
            _ctx.Log.Info($"Notifications in the Social menu: {result}");
        }
        for (var i = 0; _menu.Added && i < 3; i++)
            if (_menu[i + 1] != On((Kind)i)) Set((Kind)i, _menu[i + 1]);

        if (!_listed && _game.SoundsFound && _game.Sounds() is { Count: > 0 } sounds)
        {
            _listed = true;
            var missing = Numbers.Where(n => !sounds.Contains(n)).ToList();
            _ctx.Log.Info(missing.Count == 0 ? "All three sounds are there." : $"The game has no sound {string.Join(", ", missing)}.");
        }

        var tells = _game.Tells;
        if (tells != _tells)
        {
            _tells = tells;
            Ring(Kind.Tell, now);
        }

        if (!_game.Requests(_party, _card)) return;
        _time += 0.25;                       // counts only while the game's menus run, not on loading screens
        var party = New(_party, _seenParty);
        var card = New(_card, _seenCard);
        if (_primed && party) Ring(Kind.Party, now);
        if (_primed && card) Ring(Kind.Card, now);
        _primed = true;                      // what was already open when the plugin started stays quiet
    }

    // True when someone is on the list who was not there in the last 5 seconds. The gap keeps a list that the game
    // empties and fills again, as on an area change, from ringing twice.
    private bool New(HashSet<Guid> now, Dictionary<Guid, double> seen)
    {
        var any = false;
        foreach (var id in now)
        {
            any |= !seen.ContainsKey(id);
            seen[id] = _time;
        }
        foreach (var id in seen.Where(s => _time - s.Value > 5).Select(s => s.Key).ToList()) seen.Remove(id);
        return any;
    }

    private void Ring(Kind kind, double now)
    {
        if (!On(kind) || now - _last[(int)kind] < 1) return;
        _last[(int)kind] = now;
        _game?.Play(Numbers[(int)kind]);
    }

    private bool On(Kind k) => k switch { Kind.Party => _config.PartyOn, Kind.Tell => _config.TellOn, _ => _config.CardOn };

    private void Set(Kind k, bool on)
    {
        if (k == Kind.Party) _config.PartyOn = on; else if (k == Kind.Tell) _config.TellOn = on; else _config.CardOn = on;
        if (_menu is { Added: true }) _menu[(int)k + 1] = on;
        _ctx.SaveConfig(_config);
    }

    private string Status()
    {
        if (_game == null) return "Waiting for the game...";
        if (_game.AllFound) return "On.";
        if (_tries < 6) return "Starting...";
        var missing = new List<string>();
        if (!_game.SoundsFound) missing.Add("the game's sounds");
        if (!_game.RequestsFound) missing.Add("party invites and card requests");
        if (!_game.TellsFound) missing.Add("tells");
        return $"Not working: {string.Join(" and ", missing)}. If the game was just updated, the addon needs an update too.";
    }

    public void Draw() { }

    public void DrawSettings()
    {
        Ui.TextWrapped(Status());
        if (_menu is { Added: true }) Ui.TextWrapped("Also in the game: Social > Notifications.");
        for (var i = 0; i < 3; i++)
        {
            var on = On((Kind)i);
            if (Ui.Checkbox(Names[i], ref on)) Set((Kind)i, on);
        }
    }
}
