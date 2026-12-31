using System.Runtime.InteropServices;
using ChaosGate;

namespace NotificationSounds;

// Everything that touches the game. Made for client 0.1.825a; all places are found by signature.
//
// Three instructions of the game are each replaced by a jump to a small block that writes down a number for this plugin
// and then does what the replaced instruction did. (Not ArmRoot: ChaosGate before 0.8.44 has only four of those watches
// for all plugins together, and other plugins can hold them all.)
//
// Sounds: the game's sound engine has a function "play common effect" (engine, number, 0) that the menus use for their
// clicks. It takes the engine's own locks. The engine's address is noted where the game hands out each frame's sounds.
// The effects are a table of 8-byte entries; byte 2 is the instrument, and 0x80 or more means the number is not used.
//
// Requests: the game's menu state keeps the pending card requests and party requests as lists (pointer, count). An entry
// is 0xA8 bytes with the other player's 16-byte id at +0x18. Only read. Its address is noted when the menus are updated.
//
// Tells: where the game adds a new chat line to the log, it compares the sender with the player. The block after that
// adds 1 to a counter when the sender is someone else and the channel is Tell. The message itself is not read.
internal sealed unsafe class Game : IDisposable
{
    private const string PlaySig = "55 41 57 41 56 41 55 41 54 56 57 53 48 81 EC F8 00 00 00 48 8D AC 24 80 00 00 00 48 C7 45 70 FE FF FF FF 4C 89 C7 48 89 D3 48 89 CE 48 89 4D E0 4C 8D B1 08 02 00 00";
    private const string TableSig = "48 8B 86 E8 00 00 00 48 3B 98 98 03 00 00 0F 83 ?? ?? ?? ?? 48 8B 80 90 03 00 00 48 8D 4B EF 48 83 F9 03 73 2D";
    private const string EngineSig = "48 8B 85 78 04 00 00 83 38 FE 75 39 48 83 BD 98 01 00 00 00";
    private const string MenuSig = "55 41 57 41 56 41 55 41 54 56 57 53 B8 18 15 00 00 E8 ?? ?? ?? ?? 48 29 C4 48 8D AC 24 80 00 00 00 44 0F 29 85 80 14 00 00 66 0F 7F BD 70 14 00 00 0F 29 B5 60 14 00 00 48 C7 85 58 14 00 00 FE FF FF FF 4D 89 C6 48 89 D3 48 89 CE 41 80 B8 46 09 00 00 09 4C 89 85 48 14 00 00 48 89 95 38 14 00 00";
    private const string PartySig = "4C 8B 86 ?? ?? ?? ?? 48 8B 04 0E 48 8B 4C 0E 08 48 69 96 ?? ?? ?? ?? A8 00 00 00 48 85 D2";
    private const string CardSig = "4C 8B 86 ?? ?? ?? ?? 48 8B 04 0E 48 8B 4C 0E 08 48 69 96 ?? ?? ?? ?? A8 00 00 00 0F 1F 44 00 00";
    private const string TellSig = "49 8B 46 18 48 33 85 F8 13 00 00 49 8B 4E 20 48 33 8D 10 14 00 00 48 09 C1 0F B6 86 ?? ?? 00 00 75 0D 84 C0";
    private const int TellPatch = 25;                 // the movzx after the comparison, 7 bytes
    private const int MenuPatch = 0x5B;               // mov [rbp+1438h],rdx, 7 bytes; rsi = menu state
    private const int EntrySize = 0xA8, IdOffset = 0x18;
    private const string NotesKey = "ChaosGate.NotificationSounds.Notes";

    // The notes, 8 bytes each
    private const int TellNote = 0, MenuNote = 8, MenuCountNote = 16, EngineNote = 24;

    private readonly GameMemory _mem;
    private nint _play, _notes;
    private CodePatch? _tell, _menu, _engine;
    private int _partyPtr, _partyLen, _cardPtr, _cardLen;
    private long _menuCount;

    public Game(GameMemory mem) { _mem = mem; }

    public bool SoundsFound => _engine != null;
    public bool RequestsFound => _menu != null;
    public bool TellsFound => _tell != null;
    public bool AllFound => SoundsFound && RequestsFound && TellsFound;

    /// <summary>Finds whatever is not found yet.</summary>
    public void Find()
    {
        // The notes outlive the plugin, since the game may still be in a block when the plugin is turned off.
        if (_notes == 0 && (!nint.TryParse(Environment.GetEnvironmentVariable(NotesKey), out _notes) || _notes == 0))
        {
            _notes = (nint)NativeMemory.AllocZeroed(64);
            Environment.SetEnvironmentVariable(NotesKey, _notes.ToString());
        }
        if (_engine == null)
        {
            var play = _mem.Resolve("notify.play", PlaySig);
            var table = _mem.Resolve("notify.table", TableSig);
            var at = _mem.Resolve("notify.engine", EngineSig);
            if (at != 0 && table > play && play != 0 && table < play + 0x200)   // the table read is inside this very function
            {
                _play = play;
                _engine = Patch("engine", at, EngineBlock);
            }
        }
        if (_menu == null)
        {
            var menu = _mem.Resolve("notify.menu", MenuSig);
            var party = _mem.Resolve("notify.party", PartySig);
            var card = _mem.Resolve("notify.card", CardSig);
            if (menu != 0 && party > menu && card > menu && party < menu + 0x8000 && card < menu + 0x8000
                && Pair(party, out _partyPtr, out _partyLen) && Pair(card, out _cardPtr, out _cardLen))
                _menu = Patch("menu", menu + MenuPatch, MenuBlock);
        }
        if (_tell == null)
        {
            var at = _mem.Resolve("notify.tell", TellSig);
            if (at != 0) _tell = Patch("tell", at + TellPatch, TellBlock);
        }
    }

    // Replaces the first 5 of a 7-byte instruction by a jump to a block, which ends by going back to the next one.
    private CodePatch? Patch(string name, nint at, Func<nint, byte[], byte[]> body)
    {
        var old = new byte[7];
        if (_mem.ReadBytes(at, old) != 7) return null;
        var bytes = body(_notes, old);
        var cave = _mem.WriteCodeCave(name + "-note", 64, address => [.. bytes, 0xE9, .. BitConverter.GetBytes((int)(at + 7 - (address + bytes.Length + 5)))]);
        if (cave == 0) return null;
        return _mem.PatchCode(at, old.AsSpan(0, 5), (byte[])[0xE9, .. BitConverter.GetBytes((int)(cave - (at + 5)))]);
    }

    private static byte[] Abs(nint a) => BitConverter.GetBytes((long)a);

    internal static byte[] EngineBlock(nint notes, byte[] old) =>
    [
        .. old,                                      // mov rax, [rbp+478h]           the replaced instruction: rax = engine
        0x48, 0xA3, .. Abs(notes + EngineNote),      // mov [note], rax
    ];

    internal static byte[] MenuBlock(nint notes, byte[] old) =>
    [
        0x9C, 0x50,                                  // pushfq; push rax
        0x48, 0x89, 0xF0,                            // mov rax, rsi                  rsi = menu state
        0x48, 0xA3, .. Abs(notes + MenuNote),        // mov [note], rax
        0x48, 0xB8, .. Abs(notes + MenuCountNote),   // mov rax, count note
        0x48, 0xFF, 0x00,                            // inc qword [rax]
        0x58, 0x9D,                                  // pop rax; popfq
        .. old,                                      // mov [rbp+1438h], rdx          the replaced instruction
    ];

    internal static byte[] TellBlock(nint notes, byte[] old) =>
    [
        0x9C,                                        // pushfq                        zero flag = the sender is this player
        0x74, 0x17,                                  // je   done
        0x41, 0x80, 0xBE, 0xA0, 0, 0, 0, 3,          // cmp  byte [r14+0A0h], 3       channel 3 = Tell
        0x75, 0x0D,                                  // jne  done
        0x48, 0xB8, .. Abs(notes + TellNote),        // mov  rax, count note          rax is set again below
        0xF0, 0xFF, 0x00,                            // lock inc dword [rax]
        0x9D,                                        // done: popfq
        .. old,                                      // movzx eax, byte [rsi+...]     the replaced instruction
    ];

    private long Note(int offset) => _notes == 0 ? 0 : Volatile.Read(ref *(long*)(_notes + offset));

    // "mov r8,[rsi+A]" ... "imul rdx,[rsi+B],0A8h": A is the list's pointer, B its count
    private bool Pair(nint at, out int ptr, out int len)
    {
        len = 0;
        return _mem.Read(at + 3, out ptr) && _mem.Read(at + 19, out len) && ptr is > 0 and < 0x10000 && len == ptr + 8;
    }

    /// <summary>How many tells from others have come in.</summary>
    public int Tells => (int)Note(TellNote);

    /// <summary>Reads who has a request open. False when the menu state is not live right now.</summary>
    public bool Requests(HashSet<Guid> party, HashSet<Guid> card)
    {
        var count = Note(MenuCountNote);
        var menu = (nint)Note(MenuNote);
        if (_menu == null || menu == 0 || count == _menuCount) return false;
        _menuCount = count;
        return List(menu, _partyPtr, _partyLen, party) && List(menu, _cardPtr, _cardLen, card);
    }

    private bool List(nint menu, int ptr, int len, HashSet<Guid> into)
    {
        into.Clear();
        if (!_mem.Read(menu + ptr, out nint list) || !_mem.Read(menu + len, out long count) || count is < 0 or > 1000) return false;
        for (var i = 0; i < count; i++)
        {
            if (!_mem.Read(list + i * EntrySize + IdOffset, out Guid id)) return false;
            if (id != Guid.Empty) into.Add(id);
        }
        return true;
    }

    // The engine, once the game has run a frame with sound; 0 before that.
    private nint Engine(out nint table, out int count)
    {
        table = 0; count = 0;
        var engine = _engine == null ? 0 : (nint)Note(EngineNote);
        if (engine == 0 || !_mem.Read(engine, out int state) || state == -2) return 0;   // -2: no sound engine
        if (!_mem.Read(engine + 0xE0, out nint voices) || !_mem.Probe(voices, 0x17F0)) return 0;
        if (!_mem.Read(engine + 0xE8, out nint bank) || !_mem.Read(bank + 0x390, out table) || !_mem.Read(bank + 0x398, out long n)) return 0;
        if (n is < 1 or > 4096 || !_mem.Probe(table, (int)n * 8)) return 0;
        count = (int)n;
        return engine;
    }

    /// <summary>The numbers the game has a sound for; empty until the sound engine has been seen.</summary>
    public List<int> Sounds()
    {
        var r = new List<int>();
        if (Engine(out var table, out var count) == 0) return r;
        for (var i = 0; i < count; i++)
            if (_mem.Read(table + i * 8 + 2, out byte instrument) && instrument < 0x80) r.Add(i);
        return r;
    }

    public bool Play(int number)
    {
        var engine = Engine(out _, out var count);
        if (engine == 0 || number < 0 || number >= count) return false;
        ((delegate* unmanaged<nint, long, long, void>)_play)(engine, number, 0);
        return true;
    }

    public void Dispose()
    {
        _tell?.Dispose();
        _menu?.Dispose();
        _engine?.Dispose();
        _tell = _menu = _engine = null;
    }
}
