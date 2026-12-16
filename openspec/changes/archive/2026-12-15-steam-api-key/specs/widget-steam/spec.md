## MODIFIED Requirements

### Requirement: Steam Widget States
The widget MUST stay useful without a Web API key: the card shows what the PC knows (name, game, art, downloads) and
the friends area shows "Steam needs setup" in a muted line. With Steam closed the card shows my name and "Steam is
not running". An empty friends list shows the list's empty text. A stale reading is drawn with the theme's stale
treatment, as elsewhere.

#### Scenario: Not connected at 4x2
- **WHEN** the widget is 4x2 and no Web API key is set
- **THEN** the card shows my name and game, and the friends area shows "Steam needs setup"

#### Scenario: Nobody online
- **WHEN** no friend is online
- **THEN** the friends area shows "No friends online"

### Requirement: Steam Widget Taps
A tap on the card MUST open the Steam client's friends list (`steam://open/friends`); a tap on a friend opens the friend's
profile; a tap on a recent game opens it in the library. A notice that Steam needs setup leads to Steam's settings instead
(see provider-steam). Taps go through the launcher, and nothing is sent to Steam's servers.

#### Scenario: Tap a friend
- **WHEN** the user taps a friend in the list
- **THEN** the launcher opens `steam://url/SteamIDPage/<that friend's SteamID>`
