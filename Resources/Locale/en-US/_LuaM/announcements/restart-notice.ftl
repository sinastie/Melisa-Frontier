restart-notice-title = Server update
restart-notice-start = An update is being prepared. In about { $minutes ->
    [one] { $minutes } minute
   *[other] { $minutes } minutes
} the server will restart and the round will end. Finish anything important, the timer is at the top of the screen.
restart-notice-soon = The server will restart for an update in about { $minutes ->
    [one] { $minutes } minute
   *[other] { $minutes } minutes
}. The round will end, so wrap things up.
restart-notice-last = Less than a minute until the restart. The server will update and be back in about a minute, just reconnect.
restart-notice-cancel = The update is postponed and there will be no restart. Carry on.
restart-notice-shutdown = The server is updating and will be back in about a minute. Please reconnect.
restart-notice-panel = Server restart in { $time }
restart-notice-panel-now = The server is about to restart

cmd-restartnotice-desc = Shows players a timer until the server restart. Does not restart the server itself.
cmd-restartnotice-help = restartnotice <seconds|off>
cmd-restartnotice-hint = seconds until the restart or off
