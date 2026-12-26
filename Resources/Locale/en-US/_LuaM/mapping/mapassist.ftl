cmd-mapassist-desc = Mapping assistant: checks power and atmos on the grid, shows mistakes and tells how to fix them.
cmd-mapassist-help = mapassist

map-assist-tab-power = Power
map-assist-tab-atmos = Atmos
map-assist-ok = ok
map-assist-fold = Fold or unfold
map-assist-no-grid = No grid nearby. Place the first tile or fly up to a build.
map-assist-too-big = The grid is too large, checks are off for it.
map-assist-take = Take: { $item }
map-assist-link = Link
map-assist-linked = { $count ->
    [one] { $count } device linked
   *[other] { $count } devices linked
}
map-assist-linked-none = Nothing to link in this room
map-assist-load = Load
map-assist-load-value = { $load } of { $supply } kW
map-assist-sealed = Rooms without leaks
map-assist-sealed-value = { $done } of { $total }
map-assist-show-nets = Networks
map-assist-show-zone = Powered area
map-assist-show-rooms = Rooms
map-assist-show-dim = Dim the floor
map-assist-room-none = Outside
map-assist-room-number = Room { $number }

map-assist-step-generator = Generator on an HV cable
map-assist-step-substation = Substation: HV in, MV out
map-assist-step-apc = APC: MV in, LV out
map-assist-step-devices = Devices in reach of LV cable
map-assist-step-orphans = No loose cable pieces
map-assist-step-hull = Hull holds air
map-assist-step-supply = Supply: a vent in every room
map-assist-step-exhaust = Exhaust: a scrubber in every room
map-assist-step-open-ends = No open pipe ends
map-assist-step-alarms = Air alarms linked
map-assist-step-firelocks = Firelocks in doorways

map-assist-problem-generator-missing = No generator
map-assist-problem-generator-missing-fix = Place one and run an HV cable under it
map-assist-problem-generator-loose = Generator has no cable
map-assist-problem-generator-loose-fix = Run an HV cable under it
map-assist-problem-substation-missing = No substation
map-assist-problem-substation-missing-fix = Place it where HV and MV cables meet
map-assist-problem-substation-no-input = Substation has no input
map-assist-problem-substation-no-output = Substation has no output
map-assist-problem-substation-no-output-fix = Start an MV cable under it
map-assist-problem-apc-missing = No APCs at all
map-assist-problem-apc-missing-fix = Hang them in walls, one per room
map-assist-problem-apc-no-input = APC without power: { $room }
map-assist-problem-apc-no-output = APC feeds nothing: { $room }
map-assist-problem-apc-no-output-fix = Start an LV cable under it and lead it into the room
map-assist-problem-devices-unpowered = { $room }: { $count ->
    [one] { $count } device without power
   *[other] { $count } devices without power
}
map-assist-problem-devices-unpowered-fix = Extend the LV cable, it reaches 5 tiles
map-assist-problem-orphan-hv = Loose piece of HV cable
map-assist-problem-orphan-hv-fix = Connect it to the network or remove it
map-assist-problem-orphan-mv = Loose piece of MV cable
map-assist-problem-orphan-mv-fix = Connect it to the network or remove it
map-assist-problem-orphan-lv = Loose piece of LV cable
map-assist-problem-orphan-lv-fix = Connect it to the network or remove it
map-assist-problem-hull-leak = { $room }: air escapes into space
map-assist-problem-hull-leak-fix = Close the hole with a wall, a window or an airlock
map-assist-problem-supply-source-missing = No air source
map-assist-problem-supply-source-missing-fix = Put a port on the supply pipe and anchor an air canister on it
map-assist-problem-vent-missing = { $room }: no vent
map-assist-problem-vent-missing-fix = Place one on the supply pipe
map-assist-problem-vent-detached = { $room }: vent is not connected
map-assist-problem-vent-wrong-pipe = { $room }: vent is on the wrong pipe
map-assist-problem-exhaust-sink-missing = Nowhere to send waste gas
map-assist-problem-exhaust-sink-missing-fix = Put a port on the exhaust pipe and anchor an empty canister on it
map-assist-problem-scrubber-missing = { $room }: no scrubber
map-assist-problem-scrubber-missing-fix = Place one on the exhaust pipe
map-assist-problem-scrubber-detached = { $room }: scrubber is not connected
map-assist-problem-scrubber-wrong-pipe = { $room }: scrubber is on the wrong pipe
map-assist-problem-open-ends = { $count ->
    [one] { $count } open pipe end
   *[other] { $count } open pipe ends
}
map-assist-problem-open-ends-fix = Lead it to a device or remove the piece
map-assist-problem-alarm-missing = { $room }: no air alarm
map-assist-problem-alarm-missing-fix = Hang one on a wall of the room
map-assist-problem-alarm-unlinked = { $room }: air alarm is not linked to anything
map-assist-problem-alarm-unlinked-fix = { $count ->
    [0] Place a vent and a scrubber in the room first
   *[other] Will link it to the vents and scrubbers of the room
}
map-assist-problem-firelock-missing = { $count ->
    [one] { $count } door without a firelock
   *[other] { $count } doors without a firelock
}
map-assist-problem-firelock-missing-fix = In a leak the next room will lose its air too

map-assist-route-hv = { $count ->
    [one] HV cable is { $count } tile short
   *[other] HV cable is { $count } tiles short
}
map-assist-route-hv-near = HV cable is near but not joined
map-assist-route-hv-lost = HV cable does not reach it from the generator
map-assist-route-mv = { $count ->
    [one] MV cable is { $count } tile short
   *[other] MV cable is { $count } tiles short
}
map-assist-route-mv-near = MV cable is near but not joined
map-assist-route-mv-lost = Power the substation first
map-assist-route-supply = { $count ->
    [one] Supply pipe is { $count } tile short
   *[other] Supply pipe is { $count } tiles short
}
map-assist-route-supply-near = Supply pipe is near: turn towards it or check the layer
map-assist-route-supply-lost = The pipe does not reach a canister
map-assist-route-exhaust = { $count ->
    [one] Exhaust pipe is { $count } tile short
   *[other] Exhaust pipe is { $count } tiles short
}
map-assist-route-exhaust-near = Exhaust pipe is near: turn towards it or check the layer
map-assist-route-exhaust-lost = The pipe does not reach a canister

map-assist-hint-no-floor = No floor under this tile
map-assist-hint-floor-first = There is a hole: lay a tile first, then the wall
map-assist-hint-floor-only = Does not fit in a wall, place it on the floor
map-assist-hint-wall-only = Goes in a wall
map-assist-hint-cable-live = Extends the live network
map-assist-hint-cable-start = Start of the network
map-assist-hint-cable-extra = { $count ->
    [one] Will power { $count } more device
   *[other] Will power { $count } more devices
}
map-assist-hint-cable-reach = { $reach ->
    [one] Reaches { $reach } tile
   *[other] Reaches { $reach } tiles
}
map-assist-hint-start-generator = Start it under a generator
map-assist-hint-start-substation = Start it under a substation
map-assist-hint-start-apc = Start it under an APC
map-assist-hint-gap = Cannot reach the network: there is no floor between
map-assist-hint-net-far = { $count ->
    [one] { $count } tile to the network
   *[other] { $count } tiles to the network
}
map-assist-hint-apc-good = Live MV cable is here
map-assist-hint-apc-dead = MV cable is here but has no power
map-assist-hint-apc-lost = There is no live MV cable anywhere
map-assist-hint-apc-far = { $count ->
    [one] { $count } tile to the MV cable
   *[other] { $count } tiles to the MV cable
}
map-assist-hint-hv-here = HV cable: yes
map-assist-hint-hv-none = HV cable: no
map-assist-hint-mv-here = MV cable: yes
map-assist-hint-mv-none = MV cable: no
map-assist-hint-hv-live = HV input: live
map-assist-hint-hv-dead = HV input: no power
map-assist-hint-mv-live = MV input: live
map-assist-hint-mv-dead = MV input: no power
map-assist-hint-lv-here = LV output: yes
map-assist-hint-lv-none = LV output: no cable
map-assist-hint-fed = Will be powered, cable is { $distance } of { $reach } away
map-assist-hint-fed-apc = Will be powered straight from the APC
map-assist-hint-unfed = No power: cable is { $distance } away, reach is { $reach }
map-assist-hint-no-live = There is no live LV cable anywhere
map-assist-hint-firelock-good = Will cut the room off in a leak
map-assist-hint-firelock-there = Already here
map-assist-hint-firelock-bare = Goes in a doorway
map-assist-hint-wall-good = Will close the hole in the hull
map-assist-hint-wall-there = There is a wall here already
map-assist-hint-pipe-supply = Extends the supply network
map-assist-hint-pipe-exhaust = Extends the exhaust network
map-assist-hint-pipe-start = Start it from a port with a canister
map-assist-hint-port-good = Joined to the pipe, anchor a canister on it
map-assist-hint-port-bare = Turn it to a pipe, it is not joined to anything
map-assist-hint-canister-good = Anchor the canister on the port
map-assist-hint-canister-bare = It needs a port on a pipe under it
map-assist-hint-duct-good = Pipe is connected
map-assist-hint-duct-exhaust = This is an exhaust pipe, it needs supply
map-assist-hint-duct-supply = This is a supply pipe, it needs exhaust
map-assist-hint-duct-idle = There is a pipe but it does not reach a canister
map-assist-hint-duct-none = There is no connected pipe anywhere
map-assist-hint-duct-turn = Pipe is near: turn towards it or check the layer
map-assist-hint-duct-far = { $count ->
    [one] { $count } tile to the pipe
   *[other] { $count } tiles to the pipe
}
map-assist-hint-room-has = { $room }: already has one
map-assist-hint-room-lacks = { $room }: none yet
map-assist-hint-outside = This tile is outside any room
map-assist-hint-hole = Hole in the hull
map-assist-hint-hole-leak = Air escapes through it
map-assist-hint-leak = Leaks into space
map-assist-hint-dark = Power does not reach here
map-assist-hint-device = Device
map-assist-hint-generator = Generator, { $power } kW
map-assist-hint-generator-good = Stands on an HV cable
map-assist-hint-generator-bare = It needs an HV cable under it
map-assist-hint-substation = Substation
map-assist-hint-apc = APC: { $room }
map-assist-hint-powered = Powered, { $watts } W
map-assist-hint-powerless = Needs no power
map-assist-hint-unpowered = No power
map-assist-hint-unpowered-far = No power, cable is { $distance } of { $reach } away
map-assist-hint-vent-good = Supply pipe: connected
map-assist-hint-vent-bare = Supply pipe: not joined to a canister
map-assist-hint-scrubber-good = Exhaust pipe: connected
map-assist-hint-scrubber-bare = Exhaust pipe: not joined to a canister
map-assist-hint-alarm-good = Linked to the devices of the room
map-assist-hint-alarm-bare = Not linked to anything
