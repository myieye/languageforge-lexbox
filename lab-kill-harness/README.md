# Kill a real Send/Receive at random moments (throwaway, never merge)

- `driver/` runs one Send/Receive, clone or recovery in a process of its own, on the FwHeadless code of this checkout.
- `r2kill.py` starts it against a local `hg serve`, sends SIGKILL at a random moment, recovers, syncs again and checks that the edits of both sides are there. `r2clone.py` does the same with a first clone. The others are single cases.
- The paths at the top of each script and in the csproj belong to one machine; change them first. `SRC` is a project folder that `InterruptedSendReceiveTests` leaves behind when its cleanup is switched off.
- `simulator-kill-probes.patch` applies to `claude/atomic-sync-real-send-receive` and kills at each progress message.
