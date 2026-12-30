cmd-maplab-desc = Opens the mapper lab: maps, grids and saves without commands.
cmd-maplab-help = maplab

maplab-title = LABORATORY
maplab-close = Close
maplab-not-allowed = The lab is for mappers only.
maplab-unsaved-hint = This many grids are not saved yet
maplab-room-default = Map { $map }
maplab-draft = Draft of { $date }
maplab-game-map = game map
maplab-unnamed = Unnamed
maplab-sure = Sure?
maplab-undo = Bring back
maplab-save = Save
maplab-saved = Saved

maplab-tab-grids = Grids
maplab-tab-files = Files
maplab-tab-tools = Tools
maplab-tab-view = View

maplab-kind-ship = Ship
maplab-kind-station = Station
maplab-kind-debris = Debris
maplab-kind-draft = Draft

maplab-ago-now = just now
maplab-ago-minutes = { $count } min ago
maplab-ago-hours = { $count } h ago
maplab-ago-days = { $count ->
    [one] { $count } day ago
   *[other] { $count } days ago
}
maplab-size = { $width } by { $height }
maplab-state-saved = saved { $ago }
maplab-state-dirty = has changes
maplab-state-never = never saved

maplab-name-title = Name, also shown on radar
maplab-name-placeholder = For example: Fishing boat
maplab-name-empty = You will not find a grid without a name later
maplab-name-taken = This map already has a grid with that name
maplab-tag-hint = Click to give it a name
maplab-tag-unnamed = Unnamed, click to name it

maplab-action-fly = Fly to
maplab-action-rotate = Rotate
maplab-action-copy = Copy
maplab-action-delete = Delete
maplab-new-grid = New grid
maplab-from-files = From files
maplab-grids-empty = The map is empty. Start with a new grid or place a finished one from your files.

maplab-find = Search by name
maplab-filter-mine = Mine
maplab-filter-all = All mappers
maplab-filter-game = From the game
maplab-find-nothing = Nothing found. Change the search or look at the work of all mappers.
maplab-find-more = { $count ->
    [one] { $count } more map did not fit. Narrow down the name.
   *[other] { $count } more maps did not fit. Narrow down the name.
}
maplab-place = Place on this map
maplab-place-game = The lab never overwrites a game map: your changes are saved as your own copy.
maplab-place-version = Place
maplab-versions = Earlier versions
maplab-versions-none = Only one so far
maplab-version = Version { $number }, { $ago }
maplab-version-auto = Version { $number }, { $ago }, autosave
maplab-version-newest = Latest, { $ago }

maplab-aim = Working on grid "{ $name }"
maplab-aim-none = Click a grid on the map to pick it
maplab-tool-do = Do it
maplab-tool-walls = Floor under walls
maplab-tool-walls-hint = Puts plating under every wall so there are no holes
maplab-tool-rotations = Straighten walls and windows
maplab-tool-rotations-hint = Sets them straight if they got turned while building
maplab-tool-variants = Liven up the tiles
maplab-tool-variants-hint = Swaps identical tiles for scratched variants
maplab-tool-sew = Join with neighbour
maplab-tool-sew-hint = Joins two nearby grids into one
maplab-tool-swap = Replace tiles
maplab-tool-swap-hint = All floor of one kind with another
maplab-tool-swap-to = to
maplab-tool-swap-do = Replace

maplab-view-build = Easy to build
maplab-view-play = As a player sees it
maplab-view-names = Names above grids
maplab-view-markers = Markers
maplab-view-pipes = Cables and pipes under the floor
maplab-view-light = Real light and shadows
maplab-view-mesh = Tile grid
maplab-view-space = Light in the space around { $light }%

maplab-dock-items = Items
maplab-dock-tiles = Tiles
maplab-dock-decals = Decals
maplab-dock-pick = Picker
maplab-dock-erase = Eraser
maplab-dock-move = Move
maplab-dock-sew = Join
maplab-dock-helper = Helper
maplab-hint-move = Drag a grid with the mouse, it will line up with the tiles
maplab-hint-pick = Click an item and it will be in your hand

maplab-room-rename = Click to rename the map
maplab-autosave = Autosave in { $time }
maplab-save-all = Save all: { $count }
maplab-save-none = All saved
maplab-exit = Leave
maplab-exit-question = { $count ->
    [one] { $count } grid is not saved. If you leave now, these changes stay only in the autosave.
   *[other] { $count } grids are not saved. If you leave now, these changes stay only in the autosave.
}
maplab-exit-save = Save and leave
maplab-exit-anyway = Leave anyway
maplab-exit-stay = Stay

maplab-start-title = Mapper lab
maplab-start-new = New map
maplab-start-name = Map name
maplab-start-name-first = Name the map and off you go
maplab-start-create = Create and enter
maplab-start-hint = The map is separate and paused. Players do not see it and it does not affect the round.
maplab-start-rooms = Open right now
maplab-start-rooms-none = No maps yet
maplab-start-room = { $count ->
    [one] { $count } grid
   *[other] { $count } grids
}
maplab-start-room-owner = { $count ->
    [one] { $owner }, { $count } grid
   *[other] { $owner }, { $count } grids
}
maplab-start-enter = Enter
maplab-start-pick = Pick a work to continue from the latest save
maplab-start-open = Open

maplab-notice-pick-grid = Pick a grid first
maplab-notice-name-first = Give the grid a name first
maplab-notice-saved = "{ $name }" saved, version { $version }
maplab-notice-save-failed = "{ $name }" was not saved. Try again, and tell a host if it keeps happening
maplab-notice-write-failed = "{ $name }" could not be written to disk. Tell a host
maplab-notice-room-gone = This map is gone
maplab-notice-no-ghost = Could not enter the map. Become a ghost and try again
maplab-notice-no-file = This save is gone
maplab-notice-load-failed = "{ $name }" does not open, the file is broken or outdated
maplab-notice-placed = "{ $name }" is on the map
maplab-notice-new = The new grid is ready. Give it a name
maplab-notice-copied = Copy ready: "{ $name }"
maplab-notice-copy-failed = Could not make a copy
maplab-notice-deleted = Grid removed from the map
maplab-notice-restored = The grid is back in place
maplab-notice-no-neighbour = Nothing to join nearby. Move the other grid closer, within three tiles
maplab-notice-sewn = Joined into one grid
maplab-notice-walls = Plating laid under walls: { $count }
maplab-notice-rotations = Walls and windows are straight, fixed: { $count }
maplab-notice-variants = Tiles shuffled: { $count }
maplab-notice-swapped = Tiles replaced: { $count }
maplab-notice-no-tile = The grid has no such tile
