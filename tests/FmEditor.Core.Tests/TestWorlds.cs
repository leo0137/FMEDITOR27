using FmEditor.Core.Mock;
using FmEditor.Core.Players;
using FmEditor.Core.Structs;

namespace FmEditor.Core.Tests;

/// <summary>Kleine Mock-Welt mit dem ausgelieferten Layout – für Tests, die Speicher verändern.</summary>
internal sealed class TestWorld : IDisposable
{
    public const string Json = """
        {
          "objects": {
            "Nation": [ { "id": 1, "name": "Deutschland", "shortName": "GER" } ],
            "Club": [ { "id": 10, "name": "SV Nordhafen", "nation": 1, "balance": 12500000 } ],
            "Player": [
              { "id": 100, "firstName": "Jonas", "lastName": "Brenner", "dateOfBirth": "2004-05-13", "nation": 1, "club": 10,
                "currentAbility": 142, "potentialAbility": 171, "condition": 9000, "morale": 60, "finishing": 78, "consistency": 14 },
              { "id": 101, "firstName": "Lukas", "lastName": "Vogt", "nation": 1, "club": 10,
                "currentAbility": 90, "potentialAbility": 120 }
            ]
          }
        }
        """;

    public TestWorld(bool canWrite = true)
    {
        var built = MockWorldBuilder.FromJson(Json, TestConfigs.Shipped);
        Memory = built;
        if (!canWrite)
        {
            // Gleiche Daten, aber ein Provider ohne Schreibrecht.
            Memory = new ReadOnlyView(built);
        }

        Game = new GameMemory(Memory, TestConfigs.Shipped);
        Parser = new PlayerParser(TestConfigs.Shipped);
    }

    public FmEditor.Core.Memory.IMemoryProvider Memory { get; }
    public GameMemory Game { get; }
    public PlayerParser Parser { get; }

    public StructView Jonas => Game.ReadCollection("players")[0];
    public StructView Lukas => Game.ReadCollection("players")[1];

    public void Dispose() => Memory.Dispose();

    private sealed class ReadOnlyView(MockMemoryProvider inner) : FmEditor.Core.Memory.IMemoryProvider
    {
        public string DisplayName => inner.DisplayName;
        public bool CanWrite => false;
        public bool TryRead(ulong address, Span<byte> buffer) => inner.TryRead(address, buffer);
        public bool TryWrite(ulong address, ReadOnlySpan<byte> data) => false;
        public FmEditor.Core.Memory.MemoryModule? FindModule(string moduleName) => inner.FindModule(moduleName);
        public IReadOnlyList<FmEditor.Core.Memory.MemoryRegion> GetReadableRegions() => inner.GetReadableRegions();
        public void Dispose() => inner.Dispose();
    }
}
