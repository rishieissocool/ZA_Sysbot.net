using System.Collections.Generic;

namespace SysBot.Pokemon;

/// <summary>
/// Pokémon Scarlet/Violet RAM offsets
/// </summary>
public class PokeDataOffsetsSV
{



    public IReadOnlyList<long> BoxStartPokemonPointer { get; } = [0x41F0B00, 0x10, 0x10, 0x10, 0x10, 0x288, 0x978, 0x0];
    public IReadOnlyList<long> MyStatusPointer                { get; } = [0x41F0960, 0x18];
    public IReadOnlyList<long> ConfigPointer                  { get; } = [0x47350d8, 0xD8, 0x8, 0xB8, 0xD0, 0x40];
    public IReadOnlyList<long> CurrentBoxPointer              { get; } = [0x47350d8, 0xD8, 0x8, 0xB8, 0x28, 0x570];
    public IReadOnlyList<long> LinkTradePartnerNIDPointer     { get; } = [0x3EFD058, 0x1E8, 0x180, 0x80, 0x74];
    public IReadOnlyList<long> LinkTradePartnerPokemonPointer { get; } = [0x5F0E2B0, 0x128, 0x30];
    public IReadOnlyList<long> Trader1MyStatusPointer         { get; } = [0x3EFD058, 0x1D8, 0x180, 0x80, 0x74];
    public IReadOnlyList<long> Trader2MyStatusPointer         { get; } = [0x3EFD058, 0x1E8, 0x180, 0x80, 0x74];
    public IReadOnlyList<long> PortalBoxStatusPointer         { get; } = [0x475A0D0, 0x188, 0x350, 0xF0, 0x140, 0x78];
    public IReadOnlyList<long> IsConnectedPointer             { get; } = [0x3CDDF00, 0xD35];
    public IReadOnlyList<long> OverworldPointer               { get; } = [0x3CE0208, 0xE0];

    public const int BoxFormatSlotSize = 0x158;
    public const ulong LibAppletWeID = 0x010000000000100a; // One of the process IDs for the news.
}
