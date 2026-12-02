# Running EVCLI under systemd

How to install the vehicle as a systemd service on a Linux machine: published
once, started at boot, restarted when it crashes, stopped with the machine,
and spoken to over SSH and its web interface rather than at a console.

What the vehicle does when systemd starts it is what every node of WWCP_Node
does, and is explained under "Running under systemd" in
[`libs/WWCP_Node/README.md`](../libs/WWCP_Node/README.md). In short:

- **No prompt at the console.** Its command line is served over SSH alone.
- **`Type=notify`.** `systemctl start` returns once the vehicle listens, not
  merely once the process exists, and `systemctl status` shows where it
  listens.
- **A watchdog**, where the unit asks for one.
- **`systemctl reload`**: its log file, certificates and connections read
  again, without a restart.
- **Ports held by systemd**, where a `.socket` unit stands beside the service.
- **A log for the journal**, with a syslog priority on every line and no time
  or colour of its own.
- **Its files where systemd made room for them**: what it keeps in
  `/var/lib/evcli`, its log files in `/var/log/evcli`.

Tried on Debian 13 with systemd 257: start, the journal, SSH, HTTPS, the
watchdog, a restart after a crash, `systemctl reload`, the ports held by
systemd, `systemctl stop`, and SLAC's and the bus's `AF_PACKET` with and
without the unit's grant.


## What you need

- A Linux machine with systemd, x64. Nothing of .NET needs to be installed
  there: the vehicle is published self-contained.
- ICU on that machine, which .NET asks the system for rather than bringing
  it along - `libicu76` on Debian 13 (`libicu72` on Debian 12, `libicu74` on
  Ubuntu 24.04). Without it the program does not start - it does not even
  write its unit in step 3.
- `kill` as `/bin/kill`, for `systemctl reload` - procps on Debian and Ubuntu,
  there on every installed system but not in a minimal container image.

```
sudo apt install libicu76 procps
```
- The .NET 11 SDK wherever you build it - on that machine, or on Windows or
  another Linux machine.
- An SSH key of your own, to sign in to the vehicle's command line with.
- For a real station: the interface of the powerline modem, and for MCS the
  10BASE-T1S adapter. A vehicle against a simulated station needs neither.


## 1. Publish

From the repository root - on Windows as well, for Linux:

```
dotnet publish EVCLI --configuration Release --runtime linux-x64 --self-contained --output publish/evcli
```

Copy `publish/evcli` to the machine, as `/opt/evcli`, and make the program
executable - a copy from Windows loses the bit:

```
sudo mkdir -p /opt/evcli
sudo cp -r publish/evcli/. /opt/evcli/
sudo chmod +x /opt/evcli/cloud.charging.open.EV
```

`/opt/evcli` is only read. Under systemd nothing below it is written - the
configuration, the accounts, the certificates, the SSH host key and the log
files all go below `/var`.


## 2. Bring your SSH key

The vehicle lets in the key you give it at its first start, as `root`, its
system administrator:

```
sudo mkdir -p /etc/evcli
sudo cp ~/.ssh/id_ed25519.pub /etc/evcli/you.pub
```

Without a key of your own, one is made up at the first start, and its private
key has to be read from `/var/lib/evcli/first-start.txt` - see step 5.


## 3. Write the unit

`--systemd-unit` writes the unit instead of starting the vehicle, and starts it
with the rest of the command line - whatever you would have typed to start the
vehicle yourself:

```
/opt/evcli/cloud.charging.open.EV --systemd-unit --authorize-ssh-key root=/etc/evcli/you.pub | sudo tee /etc/systemd/system/evcli.service
```

What you might add to that command line:

| | |
|---|---|
| `--any` | the web interface and SSH on every address, not only on 127.0.0.1 - to reach the vehicle from another machine |
| `--interface <name>` | the interface of the powerline modem, rather than the first candidate |
| `--port <number>` | the web interface elsewhere than 2347; SSH follows, 20000 above it |
| `--slac-peer <host:port>`, `--t1s-transport udp` | a simulated station's SLAC and bus, instead of real hardware |

Paths on that command line are paths on the machine the unit is for. Write the
unit again whenever you change it.

Look at what was written before you start it. Two things you may want to change:

- **The watchdog.** `# WatchdogSec=30s` is there but commented out - see
  "The watchdog" below.
- **`AF_PACKET` and `CAP_NET_RAW`.** Every other node's unit allows
  `AF_INET`, `AF_INET6`, `AF_UNIX` and `AF_NETLINK` and no capability. The
  vehicle's also allows `AF_PACKET` in `RestrictAddressFamilies=` and grants
  `CAP_NET_RAW` in `AmbientCapabilities=` and `CapabilityBoundingSet=`, with
  the reason in a comment above. SLAC, EtherType 0x88E1, and the 10BASE-T1S bus
  of a megawatt coupler are Ethernet frames of its own, which it sends and
  receives itself. A vehicle without a powerline modem or a T1S adapter needs
  neither, and you may take both out again.

One line you should leave: `Environment=HOME=%S/evcli`. The user systemd makes
up for the service has no home, and .NET asks for one in every TLS handshake -
without it the web interface over HTTPS fails every handshake. A unit written
before WWCP_Node had that line lacks it: write it again.

### The ports from systemd, if you like

Beside the service, `--systemd-socket` writes a `.socket` unit, with the ports
of the same command line - the web interface's and SSH's, on `127.0.0.1` or,
with `--any`, on every address:

```
/opt/evcli/cloud.charging.open.EV --systemd-socket | sudo tee /etc/systemd/system/evcli.socket
```

systemd then holds the ports itself and hands them to the vehicle when it
starts it. They are open before the vehicle is and stay open while it restarts:
a client that connects meanwhile waits rather than being refused, and the first
one starts the vehicle where it is not running. Give `--systemd-socket` the
same `--any` and `--port` as `--systemd-unit`, or the vehicle listens on ports
of its own beside those it was handed.


## 4. Start it

```
sudo systemctl daemon-reload
sudo systemctl enable --now evcli
systemctl status evcli
```

With the `.socket` unit, enable both:

```
sudo systemctl daemon-reload
sudo systemctl enable --now evcli.socket evcli.service
```

`active (running)`, with a status line such as "Electric vehicle on
http://127.0.0.1:2347/, command line on ssh://127.0.0.1:22347.", means it
listens. If it is `failed`, the reason is in the journal (step 6).


## 5. Sign in

Over SSH, with your key:

```
ssh -p 22347 root@127.0.0.1
```

`help` says what can be typed there; `quit` or Ctrl+D leaves, and the vehicle
keeps running.

In the browser, `http://127.0.0.1:2347/` - from another machine only with
`--any`. The web interface asks for a password, and `root`'s was made up at
the first start. It is not in the journal, which the groups adm and
systemd-journal can read for months: it is in a file only the service can
read. Read it once, then delete it:

```
sudo cat /var/lib/evcli/first-start.txt
sudo rm /var/lib/evcli/first-start.txt
```


## 6. Follow it

```
journalctl -u evcli -f
journalctl -u evcli -p warning
```

The second shows only warnings and errors, since every line carries its
priority. The vehicle's own log files are in `/var/log/evcli`, the metrological
log among them.


## Reloading

```
sudo systemctl reload evcli
```

sends the vehicle SIGHUP. It reads again, without a restart:

- **its log file**, opened anew by its name - for logrotate, which renames the
  file the vehicle is writing;
- **its certificate store** - a renewed TLS certificate is served from then on;
- **its connections**, and those that changed are made again.

Not read again is the configuration file: its ports and addresses take a
restart. What could not be read is said in the journal, and the rest is read
all the same; `systemctl status` shows `reloading` meanwhile and `active
(running)` again after. The process stays the same one - `MainPID` does not
change.

If `systemctl reload` fails with `status=203/EXEC`, there is no `/bin/kill` -
install procps (see "What you need"). The vehicle keeps running all the same;
`systemd-analyze verify /etc/systemd/system/evcli.service` says so beforehand.


## The watchdog

Take the `#` from `# WatchdogSec=30s` in the unit, then:

```
sudo systemctl daemon-reload
sudo systemctl restart evcli
```

The vehicle now says it is alive every 15 seconds, half of `WatchdogSec=`. One
that has not said so for 30 seconds is killed by systemd with SIGABRT and
started again, and the journal says `Watchdog timeout`. It is said by a timer
of the process, so what it catches is a process that no longer runs anything -
a vehicle that waits for a station, or is charging for hours, keeps saying it
is alive.

`systemctl show evcli -p WatchdogUSec` says whether it is on: `30s`, or `0`
without it.


## Updating

Publish anew, and replace the program while the service is stopped:

```
sudo systemctl stop evcli
sudo rm -rf /opt/evcli
sudo mkdir -p /opt/evcli
sudo cp -r publish/evcli/. /opt/evcli/
sudo chmod +x /opt/evcli/cloud.charging.open.EV
sudo systemctl start evcli
```

With the `.socket` unit, stop `evcli.socket` as well - `sudo systemctl stop
evcli.socket evcli` - and start both again after: while systemd holds the
ports, the first connection starts the vehicle again, from a half-copied
`/opt/evcli`. Then write the units again, as in step 3, and `sudo systemctl
daemon-reload`, so that whatever a new version writes differently is there.

Everything the vehicle keeps stays where it is, in `/var/lib/evcli` - its
accounts, its certificates, its configuration and its SSH host key, so that no
SSH client takes it for an impostor afterwards.


## Removing it

```
sudo systemctl disable --now evcli.socket evcli
sudo rm -f /etc/systemd/system/evcli.service /etc/systemd/system/evcli.socket
sudo systemctl daemon-reload
sudo rm -rf /opt/evcli /etc/evcli
```

`/var/lib/evcli` and `/var/log/evcli` are left, as systemd leaves them. Delete
them as well only if you are sure: the vehicle's keys and accounts are in
there.


## When something is wrong

| What the journal says | Why, and what to do |
|---|---|
| `Couldn't find a valid ICU package installed on the system`, and exit code 134 (SIGABRT) | ICU is missing - `sudo apt install libicu76` (see "What you need"). |
| `Read-only file system` naming a path below `/opt/evcli` | Something tried to write next to the program. Under systemd every HTTP API that was given no directory for its logs writes below `/var/lib/evcli` (Hermod), and the web interface and the JSON API have their own (WWCP_Node); anything else that does it is a bug, so please report it. |
| `A connection to the web interface from ... failed before it was answered: ...` | A TLS handshake that failed on the vehicle's side, said once for each reason. `The home directory of the current user could not be determined` means a unit without `Environment=HOME=` - write it again (step 3). |
| `systemctl reload` ends in `status=203/EXEC` | No `/bin/kill` - `sudo apt install procps`. |
| `socket(AF_PACKET, ...) failed with errno 97` | `AF_PACKET` was taken out of `RestrictAddressFamilies=`, but SLAC or the bus is to run on real hardware. Put it back, together with `CAP_NET_RAW`. |
| `Watchdog timeout` | The vehicle did not say it was alive within `WatchdogSec=`. systemd kills it and starts it again. |
| `status=1/FAILURE` straight after the start, and no restart | A command line or configuration it refuses, or a port somebody else holds. Exit codes 1 and 2 are not restarted, as starting again would change nothing. The line before says which. |
