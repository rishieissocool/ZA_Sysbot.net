using Discord;
using Discord.Commands;
using Discord.Net;
using Discord.WebSocket;
using PKHeX.Core;
using System.Linq;
using System.Threading.Tasks;

namespace SysBot.Pokemon.Discord;

public static class QueueHelper<T> where T : PKM, new()
{
    private const uint MaxTradeCode = 9999_9999;

    public static async Task AddToQueueAsync(SocketCommandContext context, int code, string trainer, RequestSignificance sig, T trade, PokeRoutineType routine, PokeTradeType type, SocketUser trader)
    {
        if ((uint)code > MaxTradeCode)
        {
            await context.Channel.SendMessageAsync("Trade code should be 00000000-99999999!").ConfigureAwait(false);
            return;
        }

        try
        {
            // Try adding
            var result = AddToTradeQueue(context, trade, code, trainer, sig, routine, type, trader, out var msg);

            // Notify in channel (keep text for generic flows)
            await context.Channel.SendMessageAsync(msg).ConfigureAwait(false);

            // Build a single DM embed (no trade code; compact status)
            var position = SysCord<T>.Runner.Hub.Queues.Info.CheckPosition(trader.Id, routine).Position;
            var dmEmbed = new EmbedBuilder()
                .WithTitle("🎮 Trade Queued")
                .WithDescription("I'll message you here when your trade is starting!")
                .WithColor(new Color(0x1A, 0xBC, 0x9C))
                .AddField("📊 Status", $"```Current Position: {position}```", inline: false)
                .AddField("🎮 Discord", $"```{trader.Username}```", inline: false)
                .WithCurrentTimestamp()
                .Build();
            await trader.SendMessageAsync(embed: dmEmbed).ConfigureAwait(false);

            // Clean Up
            if (result)
            {
                // Delete the user's join message for privacy
                if (!context.IsPrivate)
                    await context.Message.DeleteAsync(RequestOptions.Default).ConfigureAwait(false);
            }
        }
        catch (HttpException ex)
        {
            await HandleDiscordExceptionAsync(context, trader, ex).ConfigureAwait(false);
        }
    }

    public static Task AddToQueueAsync(SocketCommandContext context, int code, string trainer, RequestSignificance sig, T trade, PokeRoutineType routine, PokeTradeType type)
    {
        return AddToQueueAsync(context, code, trainer, sig, trade, routine, type, context.User);
    }

    // New: Queue without sending a channel message; return details for embedding
    public static async Task<(bool added, string message, int position, double? etaMinutes, string receiving)> AddToQueueForEmbedAsync(SocketCommandContext context, int code, string trainer, RequestSignificance sig, T trade, PokeRoutineType routine, PokeTradeType type, SocketUser trader)
    {
        if ((uint)code > MaxTradeCode)
            return (false, "Trade code should be 00000000-99999999!", -1, null, string.Empty);

        try
        {
            var added = AddToTradeQueue(context, trade, code, trainer, sig, routine, type, trader, out var msg);

            int positionNum = -1;
            double? eta = null;
            string receiving = string.Empty;

            var hub = SysCord<T>.Runner.Hub;
            var info = hub.Queues.Info;

            var position = info.CheckPosition(trader.Id, routine);
            positionNum = position.Position;

            if (type == PokeTradeType.Specific && trade.Species != 0)
                receiving = GameInfo.GetStrings("en").Species[trade.Species];

            var botct = info.Hub.Bots.Count;
            if (positionNum > botct)
                eta = info.Hub.Config.Queues.EstimateDelay(positionNum, botct);

            // Clean up like the original flow: delete user's join message for privacy on success
            if (added && !context.IsPrivate)
                await context.Message.DeleteAsync(RequestOptions.Default).ConfigureAwait(false);

            return (added, msg, positionNum, eta, receiving);
        }
        catch
        {
            return (false, "An unexpected error occurred while adding to the queue.", -1, null, string.Empty);
        }
    }

    private static bool AddToTradeQueue(SocketCommandContext context, T pk, int code, string trainerName, RequestSignificance sig, PokeRoutineType type, PokeTradeType t, SocketUser trader, out string msg)
    {
        var user = trader;
        var userID = user.Id;
        var name = user.Username;

        // Get priority multiplier from role
        float multiplier = 1.0f;
        if (user is SocketGuildUser guildUser && sig == RequestSignificance.Favored)
        {
            var mgr = SysCordSettings.Manager;
            var multiplierFromRole = mgr.GetPriorityMultiplier(guildUser.Roles.Select(r => r.Id));
            multiplier = multiplierFromRole ?? SysCordSettings.HubConfig.Favoritism.Multiply;
        }

        var trainer = new PokeTradeTrainerInfo(trainerName, userID);
        var notifier = new DiscordTradeNotifier<T>(pk, trainer, code, user);
        var detail = new PokeTradeDetail<T>(pk, trainer, notifier, t, code, sig == RequestSignificance.Favored, multiplier);
        var trade = new TradeEntry<T>(detail, userID, type, name);

        var hub = SysCord<T>.Runner.Hub;
        var Info = hub.Queues.Info;
        var added = Info.AddToTradeQueue(trade, userID, sig == RequestSignificance.Owner);

        if (added == QueueResultAdd.AlreadyInQueue)
        {
            msg = "Sorry, you are already in the queue.";
            return false;
        }

        var position = Info.CheckPosition(userID, type);

        var ticketID = "";
        if (TradeStartModule<T>.IsStartChannel(context.Channel.Id))
            ticketID = $", unique ID: {detail.ID}";

        var pokeName = "";
        if (t == PokeTradeType.Specific && pk.Species != 0)
            pokeName = $" Receiving: {GameInfo.GetStrings("en").Species[pk.Species]}.";
        msg = $"{user.Mention} - Added to the {type} queue{ticketID}. Current Position: {position.Position}.{pokeName}";

        var botct = Info.Hub.Bots.Count;
        if (position.Position > botct)
        {
            var eta = Info.Hub.Config.Queues.EstimateDelay(position.Position, botct);
            msg += $" Estimated: {eta:F1} minutes.";
        }
        return true;
    }

    private static async Task HandleDiscordExceptionAsync(SocketCommandContext context, SocketUser trader, HttpException ex)
    {
        string message = string.Empty;
        switch (ex.DiscordCode)
        {
            case DiscordErrorCode.InsufficientPermissions or DiscordErrorCode.MissingPermissions:
            {
                // Check if the exception was raised due to missing "Send Messages" or "Manage Messages" permissions. Nag the bot owner if so.
                var permissions = context.Guild.CurrentUser.GetPermissions(context.Channel as IGuildChannel);
                if (!permissions.SendMessages)
                {
                    // Nag the owner in logs.
                    message = "You must grant me \"Send Messages\" permissions!";
                    Base.LogUtil.LogError(message, "QueueHelper");
                    return;
                }
                if (!permissions.ManageMessages)
                {
                    var app = await context.Client.GetApplicationInfoAsync().ConfigureAwait(false);
                    var owner = app.Owner.Id;
                    message = $"<@{owner}> You must grant me \"Manage Messages\" permissions!";
                }
            }
                break;
            case DiscordErrorCode.CannotSendMessageToUser:
            {
                // The user either has DMs turned off, or Discord thinks they do.
                message = context.User == trader ? "You must enable private messages in order to be queued!" : "The mentioned user must enable private messages in order for them to be queued!";
            }
                break;
            default:
            {
                // Send a generic error message.
                message = ex.DiscordCode != null ? $"Discord error {(int)ex.DiscordCode}: {ex.Reason}" : $"Http error {(int)ex.HttpCode}: {ex.Message}";
            }
                break;
        }
        await context.Channel.SendMessageAsync(message).ConfigureAwait(false);
    }
}
