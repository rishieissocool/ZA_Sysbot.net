using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace SysBot.Pokemon;

/// <summary>
/// Stores role ID to multiplier mappings for priority queue insertion.
/// </summary>
[TypeConverter(typeof(ExpandableObjectConverter))]
public class RolePrioritySettings
{
    [Description("List of role IDs with their priority multipliers. Higher multipliers = better position in queue.")]
    public List<RolePriorityEntry> RoleMultipliers { get; set; } = [];

    public override string ToString()
    {
        return RoleMultipliers.Count == 0
            ? "No role priorities configured"
            : $"{RoleMultipliers.Count} role priorities configured";
    }

    /// <summary>
    /// Gets the multiplier for a given role ID.
    /// </summary>
    /// <param name="roleId">The Discord role ID</param>
    /// <returns>The multiplier, or null if not found</returns>
    public float? GetMultiplier(ulong roleId)
    {
        var entry = RoleMultipliers.FirstOrDefault(e => e.RoleID == roleId);
        return entry?.Multiplier;
    }

    /// <summary>
    /// Gets the highest multiplier among all roles the user has.
    /// </summary>
    /// <param name="roleIds">List of Discord role IDs the user has</param>
    /// <returns>The highest multiplier, or null if no matching roles</returns>
    public float? GetHighestMultiplier(IEnumerable<ulong> roleIds)
    {
        float? highest = null;
        foreach (var roleId in roleIds)
        {
            var multiplier = GetMultiplier(roleId);
            if (multiplier.HasValue && (!highest.HasValue || multiplier.Value > highest.Value))
            {
                highest = multiplier;
            }
        }
        return highest;
    }
}

/// <summary>
/// Represents a role with its priority multiplier.
/// </summary>
[TypeConverter(typeof(ExpandableObjectConverter))]
public class RolePriorityEntry
{
    [Description("Discord Role ID")]
    public ulong RoleID { get; set; }

    [Description("Multiplier for queue priority. Divide queue position by this value. 2.0 = halfway through.")]
    public float Multiplier { get; set; } = 2.0f;

    [Description("Comment/description for this role")]
    public string Comment { get; set; } = string.Empty;

    public override string ToString() => $"Role {RoleID} = {Multiplier}x // {Comment}";
}

/// <summary>
/// Stores username to multiplier mappings for Twitch priority queue insertion.
/// </summary>
[TypeConverter(typeof(ExpandableObjectConverter))]
public class UsernamePrioritySettings
{
    [Description("List of Twitch usernames with their priority multipliers. Higher multipliers = better position in queue.")]
    public List<UsernamePriorityEntry> UsernameMultipliers { get; set; } = [];

    private const float DefaultTwitchMultiplier = 2.0f;

    public override string ToString()
    {
        return UsernameMultipliers.Count == 0
            ? "No username priorities configured"
            : $"{UsernameMultipliers.Count} username priorities configured";
    }

    /// <summary>
    /// Gets the multiplier for a given Twitch username.
    /// </summary>
    /// <param name="username">The Twitch username (case-insensitive)</param>
    /// <returns>The multiplier, or DefaultTwitchMultiplier if not found</returns>
    public float GetMultiplier(string username)
    {
        var entry = UsernameMultipliers.FirstOrDefault(e => 
            string.Equals(e.Username, username, StringComparison.OrdinalIgnoreCase));
        return entry?.Multiplier ?? DefaultTwitchMultiplier;
    }
}

/// <summary>
/// Represents a Twitch username with its priority multiplier.
/// </summary>
[TypeConverter(typeof(ExpandableObjectConverter))]
public class UsernamePriorityEntry
{
    [Description("Twitch Username")]
    public string Username { get; set; } = string.Empty;

    [Description("Multiplier for queue priority. Divide queue position by this value. 2.0 = halfway through.")]
    public float Multiplier { get; set; } = 2.0f;

    [Description("Comment/description for this username")]
    public string Comment { get; set; } = string.Empty;

    public override string ToString() => $"{Username} = {Multiplier}x // {Comment}";
}

