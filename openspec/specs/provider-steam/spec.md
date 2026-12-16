# provider-steam Specification

## Purpose
TBD - created by archiving change steam-provider. Update Purpose after archive.
## Requirements
### Requirement: Steam Provider Identity
The system MUST provide a first-party provider with the id `steam` and the display name Steam. It references only the
SDK and offers no sign-in. It declares one secret, `apiKey` (the user's own Steam Web API key), and one optional setting,
`steamId` (a SteamID64; empty means the account Steam is signed in to on this PC). Neither is required: the provider is ready
without them. Its sampling interval defaults to 60 seconds with a minimum of 30.

#### Scenario: Nothing to fill in
- **WHEN** the user opens Steam in the Providers section
- **THEN** it shows a Web API key field, an optional SteamID field and the sampling interval, and no Connect button

### Requirement: Local Steam Readings
On Windows, the provider MUST offer these readings from Steam's registry values and files on this PC, with no sign-in and
no network:

- `client/running` (on/off): Steam is running
- `me/name` (text): the persona name of the account signed in to Steam on this PC, or of the most recent one
- `me/playing` (on/off) and `me/game` (text, empty when not playing): the game being played
- `me/game/art` (text): the path of the game's art in Steam's library cache, empty when there is none
- `games/recent` (list): the ten most recently played games of the last 30 days, keyed by app id, with `name` (title),
  `lastPlayed` (date, detail), `hours2wks` (hours in the last two weeks, one decimal, status), `hours` (total hours),
  `art` (image) and `link` (`steam://nav/games/details/<appid>`); empty text "No games played recently"
- `downloads` (list): games downloading or updating, keyed by app id, with `name` (title), `state` (Downloading,
  Updating, Queued or Paused; detail), `progress` (percent, status), `art` (image); unit "downloads", empty text "Nothing
  downloading"
- `download/progress` (percent) and `download/name` (text): the first active download, for a gauge; unavailable with the
  reason "Nothing downloading" when there is none

#### Scenario: Start a game
- **WHEN** a widget shows `steam:me/game` and the user starts a game in Steam
- **THEN** the reading changes to the game's name within two seconds, without waiting for the sampling interval

#### Scenario: An update downloads
- **WHEN** Steam updates a game while `steam:downloads` is shown
- **THEN** the list holds the game with the state Updating and its progress, and the progress rises as the download runs

#### Scenario: Offline
- **WHEN** the PC has no network and Steam runs in offline mode
- **THEN** every local reading works

### Requirement: Who I Am
The provider MUST take the local account from this PC: the account signed in to the running Steam client, or, while Steam does
not run, the most recent account in Steam's login file. The connected readings are those of the configured `steamId`, or of the
local account when it is empty. When the configured account differs from the client's account, the local readings stay the
client's and the log says once that the two differ, without naming either. With no `steamId` and no local account, the
connected readings are unavailable with `Enter your SteamID in Settings`.

#### Scenario: Steam closed
- **WHEN** Steam is not running
- **THEN** `client/running` is off, `me/game` is empty and `me/name` is the most recent account's persona name

#### Scenario: No account to ask about
- **WHEN** a Web API key is set, `steamId` is empty and Steam is not installed
- **THEN** the connected readings say `Enter your SteamID in Settings` and Steam's servers are not called

### Requirement: Connected Steam Readings
When a Web API key is set, the provider MUST offer:

- `me/state` (text): Online, Away, Busy, Snooze, Looking to trade, Looking to play or Offline
- `me/avatar` (text): the path of my avatar in the cache, empty when there is none
- `friends/online` (list): friends who are not offline, those playing first, then by name; keyed by SteamID, with `name`
  (title), `game` (detail, absent when not playing), `state` (status), `avatar` (image) and `link`
  (`steam://url/SteamIDPage/<steamid>`); unit "online", empty text "No friends online"
- `friends/playing` (list): the same rows, only friends playing a game; unit "playing", empty text "Nobody is playing"

They come from Steam's documented Web API (`ISteamUser/GetFriendList`, `GetPlayerSummaries`) with the user's key. Without a
key, these readings are unavailable with the reason `Steam needs setup`. When the account's friends list is private,
`friends/online` and `friends/playing` are unavailable with `Your Steam friends list is private; make it public to show friends`
and `me/state` and `me/avatar` still work. Friends Steam does not report on are treated as offline. A game's name is taken from
this PC when the game is installed, otherwise from Steam's store by its id once and cached; until it is known the row has no
game.

#### Scenario: Friends playing in the stats widget
- **WHEN** a stats slot shows `steam:friends/playing` and three friends are in a game
- **THEN** it shows 3 playing

#### Scenario: Not connected
- **WHEN** the List widget shows `steam:friends/online` before a key is set
- **THEN** it shows "Steam needs setup"

#### Scenario: Private friends list
- **WHEN** the key is valid and the account's friends list is private
- **THEN** `me/state` shows my state and the friends readings say the friends list is private

#### Scenario: A friend starts a game
- **WHEN** a friend starts a game
- **THEN** within one sampling interval the friend moves to the top of `friends/online` with the game's name, and appears
  in `friends/playing`

### Requirement: Steam Provider Cost
The provider MUST do only the work its subscribed readings need. It MUST NOT watch the registry while no `me/` or
`client/` reading is subscribed, read `localconfig.vdf` while `games/recent` is not, read manifests while no download
reading is, or call Steam's servers while no connected reading is. The friend list is fetched at most every 10 minutes and
friends' states at the sampling interval. Avatars are downloaded only for friends in a subscribed list and kept in the data
folder's cache (at most 300, least recently used removed); game names looked up at Steam's store are cached for good, at
most 5 lookups per sample.

#### Scenario: Only my game is shown
- **WHEN** the only Steam reading shown is `me/game`
- **THEN** the provider makes no network request and reads no file except when the registry says the game changed

#### Scenario: Deck hidden
- **WHEN** the deck is hidden and nothing shows a Steam reading
- **THEN** the provider makes no requests

### Requirement: Steam Files And Faults
Steam's text files MUST be read with a parser that rejects what it does not understand rather than guessing. A file that is
missing, locked or cut off while Steam writes it leaves the readings that depend on it with their last values (stale) and
is logged once per file per cause; the next change of the file is read again. Steam not installed, or not on Windows,
makes the local readings unavailable with the reason `Steam is not installed on this PC`.

#### Scenario: Manifest written while read
- **WHEN** an `appmanifest` file is cut off because Steam was writing it
- **THEN** `downloads` keeps its last value and is updated on the next change of the file

#### Scenario: No Steam
- **WHEN** Steam is not installed
- **THEN** `steam:me/game` is unavailable with the reason `Steam is not installed on this PC`

### Requirement: Steam Privacy
The provider MUST send nothing before the user sets a Web API key. After that it sends requests only to
`api.steampowered.com` (the friend list and states, with the key), `store.steampowered.com` (a game's name by its id) and
Steam's avatar host, and only while a connected reading is shown. It MUST NOT write persona names, account names, SteamIDs,
game names or the key to the log.

#### Scenario: The log of a busy evening
- **WHEN** friends come online and start games while the deck shows them
- **THEN** the log has no name, game, SteamID or key, only state changes, counts and errors

### Requirement: Steam Provider Samples
The provider MUST carry sample data covering every reading: a fictional persona playing a fictional game, fictional
friends online and playing with sample avatars that travel in the assembly, recent games and one update in progress, so
that previews, the golden images, the site and `--demo` draw Steam without Steam, a sign-in or the network. The sample
names no real game or person.

#### Scenario: Preview on Linux
- **WHEN** `urdeck-cli preview render --widget urdeck.widgets.steam --widget-size 4x2` runs on Linux
- **THEN** a picture of the card and a friends list is produced from the sample

### Requirement: Steam Is Available When The Client Is Installed
The Steam provider MUST declare itself available on a PC where the Steam client is installed (a Steam path is recorded)
and not available otherwise. It is ready whenever it is available: no key is needed for it to be offered, since its local
readings work without one, and its friends readings keep saying Steam needs setup. When it is not available its guidance
says Steam is not installed and links to Steam's download page. Whether Steam is installed is decided again when readiness
is next asked, so installing Steam is noticed without restarting the host.

#### Scenario: Not installed
- **WHEN** the Steam client is not installed
- **THEN** the pickers offer no Steam readings and the Providers section lists Steam as not available, with "Get Steam"

#### Scenario: Installed, not signed in
- **WHEN** the Steam client is installed and no Web API key is set
- **THEN** Steam's readings are offered in the pickers, its local readings work, and its friends readings say Steam needs setup

#### Scenario: Installed after the host started
- **WHEN** the user installs Steam while UrDeck runs and then opens the picker
- **THEN** Steam is offered without restarting UrDeck

### Requirement: The Steam Widget Leads To Steam's Settings
When a part of the Steam widget cannot be shown because Steam needs setup (no API key or a refused one, not installed), its
notice MUST say so in the provider's wording and a tap on the notice MUST open Steam in the Providers section (see
launcher). The tap MUST NOT start the Steam client. Where the widget shows real data, its taps keep their meaning: a
friend's profile, a game, the friends list.

#### Scenario: Not connected
- **WHEN** Steam is installed and has no API key and the user taps the friends area
- **THEN** the editor opens on Steam in the Providers section, and the Steam client is not started

#### Scenario: Not installed
- **WHEN** Steam is not installed and the user taps the notice
- **THEN** the editor opens on Steam's page, which says Steam is not installed and links to the download

#### Scenario: Connected
- **WHEN** Steam is connected and the user taps a friend
- **THEN** that friend's profile opens, as before

### Requirement: Steam Web API Key
When Steam refuses the Web API key (a wrong, revoked or never-activated key), the connected readings MUST become unavailable
with `Steam rejected the API key; check it in Settings` and the provider MUST call Steam no more until the key changes. When
Steam cannot be reached, the connected readings are stale with their last values and the provider retries with the usual
back-off. The key lives in Windows Credential Manager or the environment variable, never in the configuration file or the log.

#### Scenario: A wrong key
- **WHEN** the user pastes a key Steam does not accept
- **THEN** the connected readings say Steam rejected the key, local readings keep working, and Steam is not called again until the key is changed

