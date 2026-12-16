// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Patrick Bigler

using UrDeck.Engine.Diagnostics;

namespace UrDeck.Engine.Editor;

/// <summary>
/// Which provider the Providers section focuses (scrolled into view and expanded) when something asks for it: a "Set up"
/// button or the settings launch target. Kept out of XAML so the rule is tested on Linux.
/// </summary>
public static class ProviderFocus
{
    /// <summary>
    /// The id, as the section knows it, of the provider asked for; null when it names none that is loaded (an empty or unknown id
    /// opens the section with nothing focused, and an unknown one is logged once).
    /// </summary>
    public static string? Resolve(IEnumerable<string> loadedIds, string? requested)
    {
        if (string.IsNullOrWhiteSpace(requested))
            return null;
        string? found = loadedIds.FirstOrDefault(id => string.Equals(id, requested.Trim(), StringComparison.OrdinalIgnoreCase));
        if (found == null)
            UrDeckLog.Warn($"Settings: no provider '{requested.Trim()}' is loaded; showing Providers without a selection.");
        return found;
    }
}
