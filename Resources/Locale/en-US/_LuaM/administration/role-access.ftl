access-title = Access rights
access-close = Close
access-find = Find a player
access-tab-online = Online { $count }
access-tab-all = All { $count }
access-tab-rights = With rights { $count }
access-empty = Nobody found. Everyone who has ever joined the server is listed here.
access-empty-here = This player is not here right now.
access-search-all = Search everyone
access-pick = Pick a player on the left and the roles will appear here. A role is given at once, no need to rejoin.
access-about = { $state }. First joined { $first }, played { $played }.
access-now = Now
access-note = Mappers and admins see the new role at once
access-advanced = Advanced role settings
access-undo = Undo

access-place-lobby = in the lobby
access-place-lab = in the lab
access-place-ghost = in the round, observer
access-place-round = in the round
access-place-job = in the round, { $job }
access-place-offline = last seen { $when }
access-when-today = today at { $time }
access-when-yesterday = yesterday at { $time }
access-when-date = { $month ->
    [1] January { $day }
    [2] February { $day }
    [3] March { $day }
    [4] April { $day }
    [5] May { $day }
    [6] June { $day }
    [7] July { $day }
    [8] August { $day }
    [9] September { $day }
    [10] October { $day }
    [11] November { $day }
   *[12] December { $day }
}
access-played-hours = { $count } h
access-played-minutes = { $count } min

access-role-player = Player
access-role-player-hint = A regular player with no rights
access-role-mapper = Mapper
access-role-mapper-hint = Builds in the lab, does not touch the round
access-role-moderator = Moderator
access-role-moderator-hint = Reports, logs, kicks and bans
access-role-admin = Admin
access-role-admin-hint = Everything a moderator has, plus spawning and events
access-role-host = Host
access-role-host-hint = Can do anything, even change rights
access-role-custom = Custom
access-host-sure = A host can take rights from anyone. Press again if you are sure
access-lock-founder = Server founder. The Host rank is permanent and cannot be removed here.
access-lock-self = This is you. Your own rights cannot be changed here, so you do not lose them by accident.
access-custom = These rights were set by hand. Picking a role will replace them.
access-pause = Rights on pause
access-pause-hint = The role stays, but nothing works until you turn this off
access-paused-mark = { $role }, paused

access-can = { $role } can
access-cannot = Cannot
access-can-nothing = Just play
access-cannot-nothing = Nothing is off limits for a host
access-ability-0 = Build on their own maps in the lab
access-ability-1 = Answer player reports
access-ability-2 = Read logs and notes
access-ability-3 = Kick and ban
access-ability-4 = Spawn items and creatures
access-ability-5 = Change the round and events
access-ability-6 = Give rights to others
access-ability-7 = Configure the server

access-done-role = { $name }: now { $role }
access-done-none = { $name }: rights removed
access-done-paused = { $name }: rights paused
access-done-resumed = { $name }: rights work again
access-done-undo = { $name }: back as it was
access-refused = Did not work: this needs higher rights, or this player cannot be changed
