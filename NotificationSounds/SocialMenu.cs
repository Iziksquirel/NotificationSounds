using System.Buffers.Binary;
using System.Runtime.InteropServices;
using ChaosGate;

namespace NotificationSounds;

/// <summary>
/// Adds "Notifications" to the game's SOCIAL menu, with a switch each for party invites, tells and card requests.
/// The code is in dev/social_menu.asm. It is only put in when all the game code that it relies on looks exactly as in
/// client 0.1.825a; in any other version the menu stays as it is and the switches are in the plugin's settings only.
/// </summary>
internal sealed unsafe class SocialMenu : IDisposable
{
    private const string ListSig = "55 41 57 41 56 41 55 41 54 56 57 53 48 81 EC 88 00 00 00 48 8D AC 24 80 00 00 00 48 C7 45 00 FE FF FF FF 44 89 C3 48 89 D7 48 89 CE";
    private const long List = 0x1406C2EA0;           // where that is in 0.1.825a; the other addresses below are too
    private const string NotesKey = "ChaosGate.NotificationSounds.Menu";

    // The table at the end of the blocks: 0 = the notes, else a game address
    private static readonly long[] Table =
    [
        0, 0x1414D7B90, 0x1406B79E0, 0x140C30D30, 0x1406C325A, 0x1406C3AFC, 0x1406C3B7D, 0x1406C34B4,
        0x1406E6CA6, 0x143955118, 0x1406E6D14, 0x1406B7C2C, 0x14014ACA0, 0x1406BAE44, 0x1406BB1F2,
    ];

    // Which block goes where, in the order they are put in. The list is last, so the entry shows only once all is ready.
    private static readonly (int Block, long At)[] Places =
        [(3, 0x1406B7C20), (2, 0x1406E6D0B), (5, 0x1406BB1EA), (1, 0x1406C34A9), (4, 0x1406EE399), (0, 0x1406C3252)];

    private readonly List<CodePatch> _patches = new();
    private byte* _notes;

    public bool Added => _patches.Count == Places.Length;

    public string Add(GameMemory mem)
    {
        var list = mem.Resolve("notify.list", ListSig);
        if (list == 0) return "not found";
        foreach (var (at, code) in SocialMenuCode.Expected)
        {
            var now = new byte[code.Length];
            if (mem.ReadBytes(list + at, now) != now.Length || !now.AsSpan().SequenceEqual(code)) return $"different at {at:X}";
        }
        nint Real(long address) => (nint)(list + (address - List));

        // Outlives the plugin, as the blocks do.
        if (!nint.TryParse(Environment.GetEnvironmentVariable(NotesKey), out var notes) || notes == 0)
        {
            notes = (nint)NativeMemory.AllocZeroed(64);
            Environment.SetEnvironmentVariable(NotesKey, notes.ToString());
        }
        _notes = (byte*)notes;
        _notes[0] = 0;

        var blocks = (byte[])SocialMenuCode.Code.Clone();
        int Offset(int i) => BinaryPrimitives.ReadInt32LittleEndian(blocks.AsSpan(i * 4));
        for (var i = 0; i < Table.Length; i++)
            BinaryPrimitives.WriteInt64LittleEndian(blocks.AsSpan(Offset(6) + i * 8), Table[i] == 0 ? notes : Real(Table[i]));
        var cave = mem.WriteCodeCave("social-menu", blocks.Length, _ => blocks);
        if (cave == 0) return "no room for the code";

        foreach (var (block, where) in Places)
        {
            var at = Real(where);
            var old = new byte[5];
            if (mem.ReadBytes(at, old) != 5) { Dispose(); return "not readable"; }
            var jump = new byte[5];
            jump[0] = old[0] == 0xE8 ? (byte)0xE8 : (byte)0xE9;      // the title is a call and stays one
            BinaryPrimitives.WriteInt32LittleEndian(jump.AsSpan(1), (int)(cave + Offset(block) - (at + 5)));
            var skip = jump[0] == 0xE8 ? 1 : 0;                      // its first byte is in another 8-byte block
            var patch = mem.PatchCode(at + skip, old.AsSpan(skip), jump.AsSpan(skip));
            if (patch == null) { Dispose(); return $"not changed at {where:X}"; }
            _patches.Add(patch);
        }
        return "added";
    }

    /// <summary>The switches as the menu shows them: 1 party invites, 2 tells, 3 card requests.</summary>
    public bool this[int i]
    {
        get => _notes[i] != 0;
        set => _notes[i] = value ? (byte)1 : (byte)0;
    }

    public void Dispose()
    {
        for (var i = _patches.Count - 1; i >= 0; i--) _patches[i].Dispose();
        _patches.Clear();
    }
}
