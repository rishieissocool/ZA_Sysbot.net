using PKHeX.Core;
using SysBot.Base;
using System;
using System.IO;

namespace SysBot.Pokemon.Twitch
{
    public static class TwitchCommandsHelper<T> where T : PKM, new()
    {
        public static bool AddToWaitingList(string setstring, string display, string username, ulong mUserId, bool sub, out string msg)
        {
            if (!TwitchBot<T>.Info.GetCanQueue())
            {
                msg = "Sorry, I am not currently accepting queue requests!";
                return false;
            }

            try
            {
                // Must be PA9 for SV custom command
                if (typeof(T) != typeof(PA9))
                {
                    msg = $"@{username}: This bot only accepts SV custom commands (PA9).";
                    return false;
                }

                var parameters = SysBot.Pokemon.PokemonModifier.ParseTradeCommand(setstring);
                if (!parameters.TryGetValue("Pokemon", out var monName))
                {
                    msg = $"@{username}: Missing `Pokemon` parameter in the command.";
                    return false;
                }

                // Resolve library folder
                var lib = TwitchBot<T>.Info.Hub.Config.Folder.PokemonLibraryFolder;
                if (string.IsNullOrWhiteSpace(lib) || !Directory.Exists(lib))
                {
                    msg = $"Skipping trade, @{username}: Pokémon library folder is not configured.";
                    return false;
                }

                // Resolve .pk9 file path
                var file = SysBot.Pokemon.PokemonModifier.ResolvePk9Path(lib, monName, s => LogUtil.LogText(s));
                if (string.IsNullOrEmpty(file) || !File.Exists(file))
                {
                    msg = $"Skipping trade, @{username}: Could not find file for {monName}.";
                    return false;
                }

                byte[] data = File.ReadAllBytes(file);

                // Apply modifiers if any additional parameters exist
                if (parameters.Count > 1)
                {
                    data = SysBot.Pokemon.PokemonModifier.ModifyPokemon(file, parameters, s => LogUtil.LogText(s));
                    if (data == null)
                    {
                        msg = $"Skipping trade, @{username}: Failed to modify Pokémon.";
                        return false;
                    }
                }

                // Build PA9 — NO legality check
                var built = new PA9(data);

                // Cast to T (must be PA9)
                if (built is not T pk)
                {
                    msg = $"Skipping trade, @{username}: Failed to convert Pokémon to expected type.";
                    return false;
                }

                // Add to queue
                var tq = new TwitchQueue<T>(pk, new PokeTradeTrainerInfo(display, mUserId), username, sub);
                TwitchBot<T>.QueuePool.RemoveAll(z => z.UserName == username);
                TwitchBot<T>.QueuePool.Add(tq);

                msg = $"@{username} - added to the waiting list. Please whisper your trade code to me! " +
                      "Your request will be removed if you are too slow!";
                return true;
            }
            catch (Exception ex)
            {
                LogUtil.LogSafe(ex, nameof(TwitchCommandsHelper<T>));
                msg = $"Skipping trade, @{username}: An unexpected problem occurred.";
                return false;
            }
        }

        // --- Unchanged helper methods ---
        public static string ClearTrade(string user)
        {
            var result = TwitchBot<T>.Info.ClearTrade(user);
            return GetClearTradeMessage(result);
        }

        public static string ClearTrade(ulong userID)
        {
            var result = TwitchBot<T>.Info.ClearTrade(userID);
            return GetClearTradeMessage(result);
        }

        public static string GetCode(ulong parse)
        {
            var detail = TwitchBot<T>.Info.GetDetail(parse);
            return detail == null
                ? "Sorry, you are not currently in the queue."
                : $"Your trade code is {detail.Trade.Code:0000 0000}";
        }

        private static string GetClearTradeMessage(QueueResultRemove result)
        {
            return result switch
            {
                QueueResultRemove.CurrentlyProcessing => "Looks like you're currently being processed! Did not remove from queue.",
                QueueResultRemove.CurrentlyProcessingRemoved => "Looks like you're currently being processed! Removed from queue.",
                QueueResultRemove.Removed => "Removed you from the queue.",
                _ => "Sorry, you are not currently in the queue.",
            };
        }
    }
}
