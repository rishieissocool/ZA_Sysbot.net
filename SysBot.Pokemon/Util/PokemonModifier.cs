using PKHeX.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace SysBot.Pokemon
{
    public static class PokemonModifier
    {
        private static readonly HashSet<ushort> MegaStoneIds = new() { 659, 660, 661, 662, 663, 664, 665, 666, 667, 668, 669, 670 };

        public static byte[] ModifyPokemon(string filePath, Dictionary<string, string> parameters, Action<string> log)
        {
            if (!File.Exists(filePath) || !filePath.EndsWith(".pk9", StringComparison.OrdinalIgnoreCase))
            {
                log($"Invalid or missing .pk9 file path: {filePath}");
                return null;
            }

            try
            {
                byte[] data = File.ReadAllBytes(filePath);
                PA9 pkm = new PA9(data);
                var strings = GameInfo.GetStrings("en");

                if (ModifyPokemon(pkm, strings, parameters, log))
                {
                    var analysis = new LegalityAnalysis(pkm);
                    if (!analysis.Valid)
                    {
                        log($"Legality issues for {strings.Species[pkm.Species]}: {analysis.Report()}");
                        pkm.FixRelearn();
                        pkm.RefreshChecksum();
                        analysis = new LegalityAnalysis(pkm);
                        log($"Post-fix legality: {analysis.Valid}");
                    }

                    return pkm.EncryptedPartyData;
                }

                log("Failed to modify the Pokémon.");
                return null;
            }
            catch (Exception ex)
            {
                log($"Error loading .pk9 file: {ex.Message}");
                return null;
            }
        }

        private static bool ModifyPokemon(PA9 pkm, GameStrings strings, Dictionary<string, string> parameters, Action<string> log)
        {
            Random rand = new Random();

            // 1. Encryption Constant
            pkm.EncryptionConstant = NextUInt32(rand);
            log("Rerolled Encryption Constant (EC)");

            // 2. Shiny (PID handling + intent logging moved later — no PID is committed here)
            string shinyInput = null;
            bool forceShiny = parameters.TryGetValue("Shiny", out shinyInput) && shinyInput.Equals("Yes", StringComparison.OrdinalIgnoreCase);
            bool forceNonShiny = parameters.TryGetValue("Shiny", out shinyInput) && shinyInput.Equals("No", StringComparison.OrdinalIgnoreCase);
            var speciesName = strings.Species[pkm.Species];
            if (forceShiny && PokemonLists.IsShinyLocked(speciesName))
            {
                forceShiny = false;
                forceNonShiny = true;
                log($"Requested shiny on shiny-locked species {speciesName}. Forcing non-shiny.");
            }

            if (forceShiny)
            {
                log("Set Pokémon to Shiny (PID rerolled to shiny)");
            }
            else if (forceNonShiny)
            {
                log("Set Pokémon to non-Shiny (PID rerolled to non-shiny)");
            }
            else
            {
                log("Rerolled PID (random, may be shiny)");
            }

            // 3. LEVEL: Use your original Medium Fast EXP formula
            if (parameters.TryGetValue("Level", out string levelInput) &&
                byte.TryParse(levelInput, out byte requestedLevel) &&
                requestedLevel >= 1 && requestedLevel <= 100)
            {
                byte currentLevel = pkm.Stat_Level;
                if (requestedLevel >= currentLevel + 10)
                {
                    // Medium Fast: EXP = (4 * L^3) / 5
                    pkm.EXP = (uint)((4.0 * requestedLevel * requestedLevel * requestedLevel) / 5.0);
                    pkm.Stat_Level = requestedLevel;
                    pkm.ObedienceLevel = requestedLevel;
                    log($"Set level to {requestedLevel} (was {currentLevel}) via manual EXP");
                }
                else
                {
                    log($"Level {requestedLevel} not 10+ higher than current {currentLevel}. Keeping original.");
                }
            }

            // 4. Item
            if (parameters.TryGetValue("Item", out string itemInput))
            {
                if (itemInput.Equals("None", StringComparison.OrdinalIgnoreCase))
                {
                    pkm.HeldItem = 0;
                    log("Removed held item");
                }
                else
                {
                    if (!PokemonLists.IsAllowedItem(itemInput))
                    {
                        pkm.HeldItem = 0;
                        log($"Blocked item '{itemInput}' (not allowed).");
                        return false;
                    }
                    if (PokemonLists.IsMegaStone(itemInput))
                    {
                        pkm.HeldItem = 0;
                        log("Blocked: Mega stones not allowed!");
                        return false;
                    }

                    ushort itemId = (ushort)GetItemID(itemInput, strings.Item.ToArray());
                    if (itemId != 0)
                    {
                        pkm.HeldItem = itemId;
                        log($"Set held item to {itemInput}");
                    }
                    else
                    {
                        log($"Invalid item '{itemInput}'. No change made.");
                    }
                }
            }

            // 5. Alpha
            if (parameters.TryGetValue("Alpha", out string alphaInput))
            {
                if (pkm.Species != 374) // Beldum
                {
                    pkm.IsAlpha = alphaInput.Equals("Yes", StringComparison.OrdinalIgnoreCase);
                    log($"Set Alpha to {pkm.IsAlpha}");
                }
                else
                {
                    log("Alpha status not allowed for Beldum.");
                }
            }

            // 6. Nature
            if (parameters.TryGetValue("Nature", out string natureInput))
            {
                if (!PokemonLists.IsAllowedNature(natureInput))
                {
                    log($"Invalid nature '{natureInput}'. Keeping original nature.");
                }
                else if (PokemonLists.NatureNameToValue.TryGetValue(natureInput, out Nature nature))
                {
                    if (nature == Nature.Random)
                    {
                        var values = Enum.GetValues(typeof(Nature));
                        nature = (Nature)values.GetValue(new Random().Next(0, 25)); // 0–24 only
                        log($"Set nature to Random → {nature}");
                    }
                    else
                    {
                        log($"Set nature to {nature}");
                    }

                    pkm.Nature = nature; // writes to Data[0x20]
                }
            }

            // 6. OT
            if (parameters.TryGetValue("OT", out string otInput))
            {
                if (otInput.Length <= 12 && Regex.IsMatch(otInput, @"^[a-zA-Z0-9\\s]+$"))
                {
                    pkm.OriginalTrainerName = otInput;
                    log($"Set OT to {otInput}");
                }
                else
                {
                    log($"Invalid OT name '{otInput}'. Must be 12 or fewer characters, letters, numbers, or spaces.");
                }
            }

            // NEW: Gender handling (intent + possibility check)
            int desiredGender = -1;
            byte genderRatio = pkm.PersonalInfo.Gender;
            bool isGenderless = genderRatio == 255;
            if (parameters.TryGetValue("Gender", out string genderInput))
            {
                string gen = genderInput.ToUpperInvariant();
                if (gen == "M") desiredGender = 0;
                else if (gen == "F") desiredGender = 1;

                if (desiredGender != -1)
                {
                    string target = desiredGender == 0 ? "male" : "female";
                    bool canForce = (desiredGender == 0 ? !isGenderless : !isGenderless && genderRatio > 0);
                    if (canForce)
                    {
                        log($"Forcing {target} gender.");
                    }
                    else
                    {
                        log($"Cannot force {target} gender for {speciesName}; impossible for this species. Keeping random gender.");
                        desiredGender = -1;
                    }
                }
            }

            // PID reroll with shiny + gender constraints (inlined logic from your original Generate* helpers)
            do
            {
                uint newPid = NextUInt32(rand);
                uint xorval = (uint)((newPid >> 16) ^ (newPid & 0xFFFF) ^ pkm.TID16 ^ pkm.SID16);

                // Shiny satisfaction
                bool shinySatisfied = (!forceShiny || xorval < 8) && (!forceNonShiny || xorval >= 8);

                // Gender satisfaction
                int calculatedGender = isGenderless ? 2 : ((newPid & 0xFF) < genderRatio ? 1 : 0);
                bool genderSatisfied = desiredGender == -1 || calculatedGender == desiredGender;

                if (shinySatisfied && genderSatisfied)
                {
                    pkm.PID = newPid;
                    pkm.Gender = (byte)calculatedGender;
                    break;
                }
            } while (true);

            // 7. EV LEGALITY: Run on EVERY Pokémon
            FixAndClampEVs(pkm, log);

            // 8. FINAL: Let PKHeX recalculate stats and HP
            pkm.ResetPartyStats(); // Uses IVs + EVs + Level → correct Max HP
            pkm.Heal(); // CurrentHP = Max HP → NO 1 or 1000+
            pkm.RefreshChecksum();

            return true;
        }

        // ————————————————————————————————————————
        // EV FIX: Zero → 252/252/6, Clamp ≤252, ≤510
        // ————————————————————————————————————————
        private static void FixAndClampEVs(PA9 pkm, Action<string> log)
        {
            ushort total = (ushort)(pkm.EV_HP + pkm.EV_ATK + pkm.EV_DEF + pkm.EV_SPA + pkm.EV_SPD + pkm.EV_SPE);

            // Case 1: All zero → auto-assign max legal
            if (total == 0)
            {
                pkm.EV_HP = 252;
                pkm.EV_ATK = 252;
                pkm.EV_SPE = 6;
                log("All EVs were 0 → auto-set legal 252/252/6 (510 total)");
                return;
            }

            // Case 2: Clamp per stat to 252
            bool clamped = false;
            if (pkm.EV_HP > 252) { pkm.EV_HP = 252; clamped = true; }
            if (pkm.EV_ATK > 252) { pkm.EV_ATK = 252; clamped = true; }
            if (pkm.EV_DEF > 252) { pkm.EV_DEF = 252; clamped = true; }
            if (pkm.EV_SPA > 252) { pkm.EV_SPA = 252; clamped = true; }
            if (pkm.EV_SPD > 252) { pkm.EV_SPD = 252; clamped = true; }
            if (pkm.EV_SPE > 252) { pkm.EV_SPE = 252; clamped = true; }

            // Case 3: Clamp total to 510
            total = (ushort)(pkm.EV_HP + pkm.EV_ATK + pkm.EV_DEF + pkm.EV_SPA + pkm.EV_SPD + pkm.EV_SPE);
            if (total > 510)
            {
                ushort excess = (ushort)(total - 510);

                // Reduce from Speed → Attack → HP
                if (pkm.EV_SPE >= excess)
                {
                    pkm.EV_SPE = (ushort)(pkm.EV_SPE - excess);
                }
                else
                {
                    excess = (ushort)(excess - pkm.EV_SPE);
                    pkm.EV_SPE = 0;
                }

                if (excess > 0 && pkm.EV_ATK >= excess)
                {
                    pkm.EV_ATK = (ushort)(pkm.EV_ATK - excess);
                }
                else if (excess > 0)
                {
                    excess = (ushort)(excess - pkm.EV_ATK);
                    pkm.EV_ATK = 0;
                }

                if (excess > 0 && pkm.EV_HP >= excess)
                {
                    pkm.EV_HP = (ushort)(pkm.EV_HP - excess);
                }
                else if (excess > 0)
                {
                    // Safe: pkm.EV_HP - excess could underflow, so clamp to 0
                    int result = pkm.EV_HP - excess;
                    pkm.EV_HP = (ushort)(result < 0 ? 0 : result);
                }

                log($"Total EVs {total} > 510 → clamped to 510.");
            }
            else if (clamped)
            {
                log("One or more EVs > 252 → clamped to 252 per stat.");
            }
        }
        // ————————————————————
        // Helpers
        // ————————————————————
        private static uint NextUInt32(Random rand)
        {
            uint a = (uint)rand.Next(1 << 16) << 16;
            uint b = (uint)rand.Next(1 << 16);
            return a | b;
        }

        private static int GetItemID(string name, string[] itemList)
        {
            name = name.ToLowerInvariant().Replace(" ", "").Replace("-", "");
            for (int i = 0; i < itemList.Length; i++)
            {
                if (itemList[i].ToLowerInvariant().Replace(" ", "").Replace("-", "") == name)
                    return i;
            }
            return 0;
        }
        private static int GetBallID(string name, string[] ballNames)
        {
            // Normalize input (remove spaces, hyphens, case-insensitive)
            string normalized = name.ToLowerInvariant().Replace(" ", "").Replace("-", "").Replace("é", "e");

            for (int i = 0; i < ballNames.Length; i++)
            {
                string ballName = ballNames[i].ToLowerInvariant().Replace(" ", "").Replace("-", "").Replace("é", "e");
                if (ballName == normalized)
                    return i;
            }
            return 0;
        }
        public static Dictionary<string, string> ParseTradeCommand(string message)
        {
            var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var parts = message.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 1) return parameters;

            parameters["Pokemon"] = parts[0];

            var regex = new Regex(@"(Shiny|OT|Alpha|Item|Level|Nature):([^:]+)(?=\s*(?:Shiny|OT|Alpha|Item|Level|Nature|$))", RegexOptions.IgnoreCase);
            var matches = regex.Matches(message);
            foreach (Match match in matches)
            {
                if (match.Groups.Count == 3)
                {
                    string key = match.Groups[1].Value.Trim();
                    string value = match.Groups[2].Value.Trim();
                    parameters[key] = value;
                }
            }

            // NEW: Gender parsing — looks for (M) or (F) anywhere in the message (case-insensitive, optional surrounding spaces)
            var genderRegex = new Regex(@"\(\s*([MF])\s*\)", RegexOptions.IgnoreCase);
            var genderMatch = genderRegex.Match(message);
            if (genderMatch.Success)
            {
                parameters["Gender"] = genderMatch.Groups[1].Value.ToUpperInvariant();
            }

            return parameters;
        }

        public static string? ResolvePk9Path(string libraryRoot, string pokemonName, Action<string>? log = null)
        {
            if (string.IsNullOrWhiteSpace(libraryRoot) || !Directory.Exists(libraryRoot))
                return null;

            var subdirs = Directory.EnumerateDirectories(libraryRoot, "*", SearchOption.TopDirectoryOnly);
            var folder = subdirs.FirstOrDefault(d => string.Equals(Path.GetFileName(d), pokemonName, StringComparison.OrdinalIgnoreCase));
            if (folder == null)
            {
                var candidate = Path.Combine(libraryRoot, pokemonName);
                if (Directory.Exists(candidate))
                    folder = candidate;
            }

            if (folder == null) return null;

            var files = Directory.EnumerateFiles(folder, "*_Yes.pk9", SearchOption.TopDirectoryOnly).ToList();
            if (files.Count == 0) return null;

            var preferred = files.FirstOrDefault(f => string.Equals(Path.GetFileNameWithoutExtension(f), $"{pokemonName}_Yes", StringComparison.OrdinalIgnoreCase));
            return preferred ?? files.First();
        }
    }
}
