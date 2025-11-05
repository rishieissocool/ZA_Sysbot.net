using Discord;
using Discord.Commands;
using Discord.WebSocket;
using PKHeX.Core;
using SysBot.Base;
using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SysBot.Pokemon.Discord;

[Summary("Queues new Link Code trades")]
public class TradeModule<T> : ModuleBase<SocketCommandContext> where T : PKM, new()
{
    private static TradeQueueInfo<T> Info => SysCord<T>.Runner.Hub.Queues.Info;

    [Command("tradeList")]
    [Alias("tl")]
    [Summary("Prints the users in the trade queues.")]
    [RequireSudo]
    public async Task GetTradeListAsync()
    {
        string msg = Info.GetTradeList(PokeRoutineType.LinkTrade);
        var embed = new EmbedBuilder();
        embed.AddField(x =>
        {
            x.Name = "Pending Trades";
            x.Value = msg;
            x.IsInline = false;
        });
        await ReplyAsync("These are the users who are currently waiting:", embed: embed.Build()).ConfigureAwait(false);
    }

    [Command("trade")]
    [Alias("t")]
    [Summary("Makes the bot trade you the provided Pokémon file.")]
    [RequireQueueRole(nameof(DiscordManager.RolesTrade))]
    public Task TradeAsyncAttach([Summary("Trade Code")] int code)
    {
        var sig = Context.User.GetFavor();
        return TradeAsyncAttach(code, sig, Context.User);
    }

    [Command("trade")]
    [Alias("t")]
    [Summary("Makes the bot trade you a Pokémon converted from the provided Showdown Set.")]
    [RequireQueueRole(nameof(DiscordManager.RolesTrade))]
    public async Task TradeAsync([Summary("Trade Code")] int code, [Summary("Showdown Set")][Remainder] string content)
    {
        content = ReusableActions.StripCodeBlock(content);

        // SV custom command path: (prefix)trade <Pokemon> [Shiny: Yes/No] [Alpha: Yes/No] [OT: ...] [Item: ...] [Level: ...]
        try
        {
            if (typeof(T) == typeof(PA9))
            {
                var parameters = SysBot.Pokemon.PokemonModifier.ParseTradeCommand(content);
                if (parameters.TryGetValue("Pokemon", out var monName))
                {
                    var lib = SysCord<T>.Runner.Hub.Config.Folder.PokemonLibraryFolder;
                    if (string.IsNullOrWhiteSpace(lib) || !System.IO.Directory.Exists(lib))
                    {
                        await ReplyAsync("Pokémon library folder is not configured.").ConfigureAwait(false);
                        return;
                    }

                    // Resolve file path: <lib>/<Pokemon>/<Pokemon>_Yes.pk9 (always Yes)
                    var file = SysBot.Pokemon.PokemonModifier.ResolvePk9Path(lib, monName, s => LogUtil.LogText(s));
                    if (string.IsNullOrEmpty(file) || !System.IO.File.Exists(file))
                    {
                        await ReplyAsync($"Could not find file for {monName}.").ConfigureAwait(false);
                        return;
                    }

                    byte[] data;
                    if (parameters.Count == 1)
                        data = System.IO.File.ReadAllBytes(file);
                    else
                    {
                        data = SysBot.Pokemon.PokemonModifier.ModifyPokemon(file, parameters, s => LogUtil.LogText(s));
                        if (data == null)
                        {
                            await ReplyAsync("Failed to modify the Pokémon.").ConfigureAwait(false);
                            return;
                        }
                    }

                    var built = new PA9(data);

                    PKM pkmFinal = built;
                    if (pkmFinal is not T)
                        pkmFinal = EntityConverter.ConvertToType(built, typeof(T), out _) ?? built;

                    if (pkmFinal is T pkBuilt)
                    {
                        var sigBuilt = Context.User.GetFavor();
                        // Mirror Twitch behavior: bypass legality checks for PA9 custom pk9 path
                        // Queue without default channel message; build a single cohesive embed with queue details
                        var q = await QueueHelper<T>.AddToQueueForEmbedAsync(Context, code, Context.User.Username, sigBuilt, pkBuilt, PokeRoutineType.LinkTrade, PokeTradeType.Specific, Context.User).ConfigureAwait(false);

                        try
                        {
                            var eb = new EmbedBuilder();
                            eb.WithTitle($"{Context.User.Username}'s {monName}");
                            eb.WithDescription($"Trade request for **{monName}** has been submitted!");
                            eb.WithColor(new Color(0x1a, 0xbc, 0x9c));

                            if (parameters.TryGetValue("Item", out var item) && !string.IsNullOrWhiteSpace(item))
                                eb.AddField("🔧 Item", $"```{item}```", inline: false);
                            if (parameters.TryGetValue("Shiny", out var shiny) && !string.IsNullOrWhiteSpace(shiny))
                                eb.AddField("✨ Shiny", $"```{shiny}```", inline: false);
                            if (parameters.TryGetValue("Alpha", out var alpha) && !string.IsNullOrWhiteSpace(alpha))
                                eb.AddField("🅰️ Alpha", $"```{alpha}```", inline: false);
                            if (parameters.TryGetValue("Nature", out var nature) && !string.IsNullOrWhiteSpace(nature))
                                eb.AddField("🌿 Nature", $"```{nature}```", inline: false);
                            if (parameters.TryGetValue("Level", out var level) && !string.IsNullOrWhiteSpace(level))
                                eb.AddField("📈 Level", $"```{level}```", inline: false);
                            if (parameters.TryGetValue("Gender", out var gender) && !string.IsNullOrWhiteSpace(gender))
                                eb.AddField("⚧ Gender", $"```{gender}```", inline: false);
                            if (parameters.TryGetValue("OT", out var ot) && !string.IsNullOrWhiteSpace(ot))
                                eb.AddField("🧑‍🔧 OT", $"```{ot}```", inline: false);

                            // Queue status blended into the same embed
                            var statusLine = $"Current Position: {q.position}";
                            eb.AddField("📊 Status", $"```{statusLine}```", inline: false);

                            eb.AddField("🎮 Discord", $"```{Context.User.Username}```", inline: true);

                            var shinyFlag = parameters.TryGetValue("Shiny", out var shinyVal) ? shinyVal : "No";
                            var img = GetPokemonImageUrl(monName, shinyFlag);
                            if (!string.IsNullOrWhiteSpace(img))
                                eb.WithImageUrl(img);

                            eb.WithCurrentTimestamp();
                            eb.WithFooter(footer =>
                            {
                                footer.Text = "Rishie's Lab";
                            });

                            await ReplyAsync(embed: eb.Build()).ConfigureAwait(false);

                            // Also DM the user with the same cohesive embed
                            var dmEb = new EmbedBuilder();
                            dmEb.WithTitle($"🎮 Trade Initiated — {Context.User.Username}'s {monName}");
                            dmEb.WithDescription($"Your trade request for **{monName}** is in progress!");
                            dmEb.WithColor(new Color(0xF1, 0xC4, 0x0F));

                            if (parameters.TryGetValue("Item", out var item2) && !string.IsNullOrWhiteSpace(item2))
                                dmEb.AddField("🔧 Item", $"```{item2}```", inline: false);
                            if (parameters.TryGetValue("Shiny", out var shiny2) && !string.IsNullOrWhiteSpace(shiny2))
                                dmEb.AddField("✨ Shiny", $"```{shiny2}```", inline: false);
                            if (parameters.TryGetValue("Alpha", out var alpha2) && !string.IsNullOrWhiteSpace(alpha2))
                                dmEb.AddField("🅰️ Alpha", $"```{alpha2}```", inline: false);
                            if (parameters.TryGetValue("Nature", out var nature2) && !string.IsNullOrWhiteSpace(nature2))
                                dmEb.AddField("🌿 Nature", $"```{nature2}```", inline: false);
                            if (parameters.TryGetValue("Level", out var level2) && !string.IsNullOrWhiteSpace(level2))
                                dmEb.AddField("📈 Level", $"```{level2}```", inline: false);
                            if (parameters.TryGetValue("Gender", out var gender2) && !string.IsNullOrWhiteSpace(gender2))
                                dmEb.AddField("⚧ Gender", $"```{gender2}```", inline: false);
                            if (parameters.TryGetValue("OT", out var ot2) && !string.IsNullOrWhiteSpace(ot2))
                                dmEb.AddField("🧑‍🔧 OT", $"```{ot2}```", inline: false);

                            var dmStatus = $"Current Position: {q.position}";
                            dmEb.AddField("📊 Status", $"```{dmStatus}```", inline: false);

                            dmEb.AddField("🎮 Discord", $"```{Context.User.Username}```", inline: true);

                            var shinyFlag2 = parameters.TryGetValue("Shiny", out var shinyVal2) ? shinyVal2 : "No";
                            var img2 = GetPokemonImageUrl(monName, shinyFlag2);
                            if (!string.IsNullOrWhiteSpace(img2))
                                dmEb.WithImageUrl(img2);

                            dmEb.WithCurrentTimestamp();
                            dmEb.WithFooter(f => f.Text = "Rishie's Lab");

                            await Context.User.SendMessageAsync(embed: dmEb.Build()).ConfigureAwait(false);
                        }
                        catch (Exception ex2)
                        {
                            LogUtil.LogSafe(ex2, nameof(TradeModule<T>));
                        }
                        return;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            LogUtil.LogSafe(ex, nameof(TradeModule<T>));
            await ReplyAsync("Unexpected error handling custom SV trade format.").ConfigureAwait(false);
            return;
        }
        var set = new ShowdownSet(content);
        var template = AutoLegalityWrapper.GetTemplate(set);
        if (set.InvalidLines.Count != 0 || set.Species is 0)
        {
            var sb = new StringBuilder(128);
            sb.AppendLine("Unable to parse Showdown Set.");
            var invalidlines = set.InvalidLines;
            if (invalidlines.Count != 0)
            {
                var localization = BattleTemplateParseErrorLocalization.Get();
                sb.AppendLine("Invalid lines detected:\n```");
                foreach (var line in invalidlines)
                {
                    var error = line.Humanize(localization);
                    sb.AppendLine(error);
                }
                sb.AppendLine("```");
            }
            if (set.Species is 0)
                sb.AppendLine("Species could not be identified. Check your spelling.");

            var msg = sb.ToString();
            await ReplyAsync(msg).ConfigureAwait(false);
            return;
        }

        try
        {
            var sav = AutoLegalityWrapper.GetTrainerInfo<T>();
            var pkm = sav.GetLegal(template, out var result);
            var la = new LegalityAnalysis(pkm);
            var spec = GameInfo.Strings.Species[template.Species];
            pkm = EntityConverter.ConvertToType(pkm, typeof(T), out _) ?? pkm;
            if (pkm is not T pk || !la.Valid)
            {
                var reason = result switch
                {
                    "Timeout" => $"That {spec} set took too long to generate.",
                    "VersionMismatch" => "Request refused: PKHeX and Auto-Legality Mod version mismatch.",
                    _ => $"I wasn't able to create a {spec} from that set.",
                };
                var imsg = $"Oops! {reason}";
                if (result == "Failed")
                    imsg += $"\n{AutoLegalityWrapper.GetLegalizationHint(template, sav, pkm)}";
                await ReplyAsync(imsg).ConfigureAwait(false);
                return;
            }
            pk.ResetPartyStats();

            var sig = Context.User.GetFavor();
            await AddTradeToQueueAsync(code, Context.User.Username, pk, sig, Context.User).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            LogUtil.LogSafe(ex, nameof(TradeModule<T>));
            var msg = $"Oops! An unexpected problem happened with this Showdown Set:\n```{string.Join("\n", set.GetSetLines())}```";
            await ReplyAsync(msg).ConfigureAwait(false);
        }
    }

    [Command("trade")]
    [Alias("t")]
    [Summary("Makes the bot trade you a Pokémon converted from the provided Showdown Set.")]
    [RequireQueueRole(nameof(DiscordManager.RolesTrade))]
    public Task TradeAsync([Summary("Showdown Set")][Remainder] string content)
    {
        var code = Info.GetRandomTradeCode();
        return TradeAsync(code, content);
    }

    [Command("trade")]
    [Alias("t")]
    [Summary("Makes the bot trade you the attached file.")]
    [RequireQueueRole(nameof(DiscordManager.RolesTrade))]
    public Task TradeAsyncAttach()
    {
        var code = Info.GetRandomTradeCode();
        return TradeAsyncAttach(code);
    }

    [Command("banTrade")]
    [Alias("bt")]
    [RequireSudo]
    public async Task BanTradeAsync([Summary("Online ID")] ulong nnid, string comment)
    {
        SysCordSettings.HubConfig.TradeAbuse.BannedIDs.AddIfNew([GetReference(nnid, comment)]);
        await ReplyAsync("Done.").ConfigureAwait(false);
    }

    private RemoteControlAccess GetReference(ulong id, string comment) => new()
    {
        ID = id,
        Name = id.ToString(),
        Comment = $"Added by {Context.User.Username} on {DateTime.Now:yyyy.MM.dd-hh:mm:ss} ({comment})",
    };

    [Command("tradeUser")]
    [Alias("tu", "tradeOther")]
    [Summary("Makes the bot trade the mentioned user the attached file.")]
    [RequireSudo]
    public async Task TradeAsyncAttachUser([Summary("Trade Code")] int code, [Remainder] string _)
    {
        if (Context.Message.MentionedUsers.Count > 1)
        {
            await ReplyAsync("Too many mentions. Queue one user at a time.").ConfigureAwait(false);
            return;
        }

        if (Context.Message.MentionedUsers.Count == 0)
        {
            await ReplyAsync("A user must be mentioned in order to do this.").ConfigureAwait(false);
            return;
        }

        var usr = Context.Message.MentionedUsers.ElementAt(0);
        var sig = usr.GetFavor();
        await TradeAsyncAttach(code, sig, usr).ConfigureAwait(false);
    }

    [Command("tradeUser")]
    [Alias("tu", "tradeOther")]
    [Summary("Makes the bot trade the mentioned user the attached file.")]
    [RequireSudo]
    public Task TradeAsyncAttachUser([Remainder] string _)
    {
        var code = Info.GetRandomTradeCode();
        return TradeAsyncAttachUser(code, _);
    }

    private async Task TradeAsyncAttach(int code, RequestSignificance sig, SocketUser usr)
    {
        var attachment = Context.Message.Attachments.FirstOrDefault();
        if (attachment == default)
        {
            await ReplyAsync("No attachment provided!").ConfigureAwait(false);
            return;
        }

        var att = await NetUtil.DownloadPKMAsync(attachment).ConfigureAwait(false);
        var pk = GetRequest(att);
        if (pk == null)
        {
            await ReplyAsync("Attachment provided is not compatible with this module!").ConfigureAwait(false);
            return;
        }

        await AddTradeToQueueAsync(code, usr.Username, pk, sig, usr).ConfigureAwait(false);
    }

    private static T? GetRequest(Download<PKM> dl)
    {
        if (!dl.Success)
            return null;
        return dl.Data switch
        {
            null => null,
            T pk => pk,
            _ => EntityConverter.ConvertToType(dl.Data, typeof(T), out _) as T,
        };
    }

    private async Task AddTradeToQueueAsync(int code, string trainerName, T pk, RequestSignificance sig, SocketUser usr, bool skipLegalChecks = false)
    {
        if (!skipLegalChecks)
        {
            if (!pk.CanBeTraded())
            {
                // Disallow anything that cannot be traded from the game (e.g. Fusions).
                await ReplyAsync("Provided Pokémon content is blocked from trading!").ConfigureAwait(false);
                return;
            }

            var cfg = Info.Hub.Config.Trade;
            var la = new LegalityAnalysis(pk);
            if (!la.Valid)
            {
                // Disallow trading illegal Pokémon.
                await ReplyAsync($"{typeof(T).Name} attachment is not legal, and cannot be traded!").ConfigureAwait(false);
                return;
            }
            if (cfg.DisallowNonNatives && (la.EncounterOriginal.Context != pk.Context || pk.GO))
            {
                // Allow the owner to prevent trading entities that require a HOME Tracker even if the file has one already.
                await ReplyAsync($"{typeof(T).Name} attachment is not native, and cannot be traded!").ConfigureAwait(false);
                return;
            }
            if (cfg.DisallowTracked && pk is IHomeTrack { HasTracker: true })
            {
                // Allow the owner to prevent trading entities that already have a HOME Tracker.
                await ReplyAsync($"{typeof(T).Name} attachment is tracked by HOME, and cannot be traded!").ConfigureAwait(false);
                return;
            }
        }

        await QueueHelper<T>.AddToQueueAsync(Context, code, trainerName, sig, pk, PokeRoutineType.LinkTrade, PokeTradeType.Specific, usr).ConfigureAwait(false);
    }

    private static string GetPokemonImageUrl(string pokemonName, string isShiny)
    {
        try
        {
            var formatted = new string(pokemonName
                .ToLowerInvariant()
                .Select(ch => char.IsLetterOrDigit(ch) ? ch : '-')
                .ToArray());
            while (formatted.StartsWith('-')) formatted = formatted[1..];
            while (formatted.EndsWith('-')) formatted = formatted[..^1];
            var spriteType = string.Equals(isShiny, "Yes", StringComparison.OrdinalIgnoreCase) ? "shiny" : "normal";
            var url = $"https://img.pokemondb.net/sprites/home/{spriteType}/{formatted}.png";
            return url;
        }
        catch
        {
            return string.Empty;
        }
    }
}
