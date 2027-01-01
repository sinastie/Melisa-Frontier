rescue-car-dock-start = Docking now. Steer away to cancel.
rescue-car-dock-none = No free docking airlock nearby.
rescue-car-dock-cancel = Docking cancelled.
rescue-car-dock-fail = Cannot reach the airlock, try another side.
rescue-car-dock-locked = The airlock is not letting the car go right now.

rescue-car-call-denied = The remote stays silent: it only answers to the trauma commander.
rescue-car-call-none = No open space nearby, the car has nowhere to stop.
rescue-car-call-done = The car is here. The arrow on the remote leads to it.

rescue-car-nav-title = Navigator
rescue-car-nav-close = Close
rescue-car-nav-closer = Zoom in
rescue-car-nav-farther = Zoom out
rescue-car-nav-me = Find the car
rescue-car-nav-where = Where to?
rescue-car-nav-hint = Click the map or pick from the list
rescue-car-nav-empty = No stations in sight.
rescue-car-nav-point = Map point
rescue-car-nav-metres = { $value } m
rescue-car-nav-kilometres = { $value } km
rescue-car-nav-time =
    { $minutes ->
        [0] { $seconds } s
       *[other]
            { $seconds ->
                [0] { $minutes } min
               *[other] { $minutes } min { $seconds } s
            }
    }
rescue-car-nav-fly = Fly
rescue-car-nav-halt = Stop
rescue-car-nav-dock = Dock
rescue-car-nav-undock = Undock
rescue-car-nav-jump = Jump
rescue-car-nav-cancel = Cancel, { $seconds } s
rescue-car-nav-jumping = Jumping
rescue-car-nav-cooling = Cooling { $seconds } s
rescue-car-nav-note-ready = { $time } to fly
rescue-car-nav-note-flying = Flying, { $time } left
rescue-car-nav-note-away = Jump reaches { $range }, { $time } to fly
rescue-car-nav-note-here = We are here
rescue-car-nav-note-here-dock = We are here, ready to dock
rescue-car-nav-note-docking = Backing onto the airlock
rescue-car-nav-note-docked = Docked
rescue-car-nav-note-docked-to = Docked to "{ $place }"
rescue-car-nav-note-charging = Charging the drive, stay buckled
rescue-car-nav-note-jumping = Crossing hyperspace
rescue-car-nav-stop = Autopilot off.
rescue-car-nav-blocked = No clear way, steer by hand.
rescue-car-nav-no-exit = No free room at the target to leave the jump.

tiles-technovoid-trauma-car = trauma car floor
