#!/bin/bash
# run-autotest.sh [mode ...] : StabbyMcStabface's unattended in-game test (StabbyAutoTest, src/).
# Modelled on ThunderFeet's tools/thunderfeet-autotest/run-autotest.sh: the Steam CLIENT with BepInEx 5.4.2360 injected
# by doorstop environment variables from a profile of its own, a fresh throwaway HOME (its own saves and prefs: the
# user's are never touched), windowed 1280 x 720, ONE client at a time.
#
# IT OPENS A GAME WINDOW: only with the owner's go.
#
# ALWAYS run it through the machine's RAM gate, from the mod folder:
#     ~/valheim-testbed/heavy.sh 12G stabby-autotest tools/stabby-autotest/run-autotest.sh all
#
# Modes (default: sp):
#   sp           single player, every feature (about 25 min)
#   control      the same game without Stabby, to compare error lines
#   bbh          beside BowsBeforeHoes: bow part off, crossbow part on
#   dualwielder  beside DualWielder: Stabby stands down; version check and config sync stay on (with a local server)
#   mp-live      local dedicated server + client, both with Stabby: server values, a rule turned off while connected
#   mp-noserver  client with Stabby, server without it: logged out with the reason
#   mp-noclient  client without Stabby, server with it: refused
#   all          every mode above
#
# Environment:
#   STABBY_DRY=1                 print the plan and what is missing; start nothing
#   STABBY_AUTOTEST_ONLY=TC      sp only: run these phase letters (A, W always; K E T M C G H R B F V N J Q S I L D U)
#   STABBY_AUTOTEST_TIMEOUT=n    seconds per mode (default by mode)
#   STABBY_AUTOTEST_DISPLAY      X display (default: $DISPLAY, else the Steam process's)
#   STABBY_AUTOTEST_DLL          another StabbyMcStabface.dll (the staleness check still applies to it)
#   STABBY_AUTOTEST_BBH          folder of Azumatt-BowsBeforeHoes (default: read-only copy from a Gale profile)
#   STABBY_AUTOTEST_DUALWIELDER  folder of RustyMods-DualWielder (same)
#   STABBY_AUTOTEST_RESULTS      output folder (default ~/valheim-testbed/autotest-stabby/results-<stamp>)
# Exit: 0 PASS, 1 FAIL, 4 NOT ASSESSED, 2 setup error (nothing run), 3 not safe to start.
set -u
HERE="$(cd "$(dirname "$(readlink -f "$0")")" && pwd)"
MOD="$(cd "$HERE/../.." && pwd)"
TB="$HOME/valheim-testbed"
BASE="$TB/autotest-stabby"
LT="${LIBS_TOOLS:-$HOME/WubarrkCODING/libs-Tools}"          # a local copy
PACKZIP="$LT/denikson-BepInExPack_Valheim-5.4.2360.zip"
FAKEHOME_SH="$LT/DEDICATED-SERVER-TESTBED/fake-home.sh"
SERVER_SH="$LT/DEDICATED-SERVER-TESTBED/run-linux-1.0-server.sh"
GAME="$HOME/.local/share/Steam/steamapps/common/Valheim"
SERVERGAME="$HOME/.local/share/Steam/steamapps/common/Valheim dedicated server"
GALE_ROOT="$HOME/.local/share/com.kesomannen.gale/valheim/profiles"   # only ever read
find_plugin() {  # $1 plugin folder, $2 dll: the first Gale profile that has it
  local d; for d in "$GALE_ROOT"/*/BepInEx/plugins/"$1"; do [ -f "$d/$2" ] && { echo "$d"; return; }; done
}
BBH_DIR="${STABBY_AUTOTEST_BBH:-$(find_plugin Azumatt-BowsBeforeHoes BowsBeforeHoes.dll)}"
DW_DIR="${STABBY_AUTOTEST_DUALWIELDER:-$(find_plugin RustyMods-DualWielder DualWielder.dll)}"
MOD_DLL="${STABBY_AUTOTEST_DLL:-$MOD/bin/Release/net48/StabbyMcStabface.dll}"
DRIVER_DLL="$HERE/bin/StabbyAutoTest.dll"
STAMP="$(date +%Y%m%d-%H%M%S)"
RESULTS="$(realpath -m "${STABBY_AUTOTEST_RESULTS:-$BASE/results-$STAMP}")"
PROFILE="$BASE/profile"
CLIENTHOME="$BASE/home"
PACK="$BASE/pack"
SPROFILE="$BASE/server-profile"
SSAVES="$BASE/server-saves"          # kept between runs, so the server's world is generated once
SHOME="$BASE/server-home"
SPORT=2560
SPASS="stabbytest1"
ALL_MODES="sp control bbh dualwielder mp-live mp-noserver mp-noclient"

MODES="${*:-sp}"
[ "$MODES" = all ] && MODES="$ALL_MODES"
for m in $MODES; do
  case " $ALL_MODES " in *" $m "*) ;; *) echo "unknown mode '$m' (one of: $ALL_MODES, or all)"; exit 2 ;; esac
done

case "$RESULTS" in "$GAME"|"$GAME"/*|"$HOME/.config/unity3d"*|*com.kesomannen.gale*) echo "refusing an output folder in $RESULTS"; exit 2 ;; esac

# Live clients only: Gale leaves valheim.x86_64 <defunct> zombies behind (FACTS, DDPlaytest).
live_clients() { for p in $(pgrep -x valheim.x86_64); do [ "$(awk '{print $3}' "/proc/$p/stat" 2>/dev/null)" != Z ] && echo "$p"; done; }
port_busy() { ss -Hlun 2>/dev/null | awk '{print $4}' | grep -q -E ":($SPORT|$((SPORT + 1)))\$"; }

# ---- test the build you ship: never against a DLL that is older than its sources
stale_mod() {
  find "$MOD" \( -path "$MOD/tools" -o -path "$MOD/bin" -o -path "$MOD/obj" -o -path "$MOD/HexiumDist" \) -prune -o \
    -type f \( -name '*.cs' -o -name '*.csproj' \) -newer "$MOD_DLL" -print
  [ "$LT/ServerSync.cs" -nt "$MOD_DLL" ] && echo "$LT/ServerSync.cs"
}
stale_driver() {
  find "$HERE" \( -path "$HERE/bin" -o -path "$HERE/obj" \) -prune -o -type f \( -name '*.cs' -o -name '*.csproj' \) -newer "$DRIVER_DLL" -print
}
build_checks() {
  local bad=0 s
  if [ ! -f "$MOD_DLL" ]; then echo "  MISSING $MOD_DLL (build StabbyMcStabface.csproj -c Release)"; bad=1
  else
    s="$(stale_mod)"
    if [ -n "$s" ]; then echo "  REFUSED: the mod DLL is OLDER than these sources, rebuild it first:"; echo "$s" | sed 's/^/    /'; bad=1; fi
  fi
  if [ ! -f "$DRIVER_DLL" ]; then echo "  MISSING $DRIVER_DLL (build tools/stabby-autotest/StabbyAutoTest.csproj -c Release)"; bad=1
  else
    s="$(stale_driver)"
    if [ -n "$s" ]; then echo "  REFUSED: the test driver DLL is OLDER than these sources, rebuild it first:"; echo "$s" | sed 's/^/    /'; bad=1; fi
  fi
  return $bad
}

# The display: never Wayland (Unity 6 picks its Wayland backend and dies before BepInEx, FACTS 2026-11-16).
DISP="${STABBY_AUTOTEST_DISPLAY:-${DISPLAY:-}}"
XAUTH="${XAUTHORITY:-}"
SPID="$(pgrep -x steam | head -1)"
if [ -n "$SPID" ] && { [ -z "$DISP" ] || [ -z "$XAUTH" ]; }; then
  [ -z "$DISP" ] && DISP="$(tr '\0' '\n' < "/proc/$SPID/environ" 2>/dev/null | sed -n 's/^DISPLAY=//p' | head -1)"
  [ -z "$XAUTH" ] && XAUTH="$(tr '\0' '\n' < "/proc/$SPID/environ" 2>/dev/null | sed -n 's/^XAUTHORITY=//p' | head -1)"
fi

echo "run-autotest.sh: modes: $MODES"
echo "  StabbyMcStabface $(md5sum "$MOD_DLL" 2>/dev/null | cut -c1-8) ($MOD_DLL)"
echo "  driver $(md5sum "$DRIVER_DLL" 2>/dev/null | cut -c1-8) ($DRIVER_DLL)"
echo "  results $RESULTS; profile $PROFILE; fake HOME $CLIENTHOME (fresh per mode); display ${DISP:-none}"

if [ "${STABBY_DRY:-}" = 1 ]; then
  build_checks && echo "  both DLLs are newer than their sources"
  for f in "$PACKZIP" "$FAKEHOME_SH" "$SERVER_SH" "$GAME/valheim.x86_64" "$SERVERGAME/valheim_server.x86_64"; do
    [ -e "$f" ] && echo "  ok      $f" || echo "  MISSING $f"
  done
  [ -f "$BBH_DIR/BowsBeforeHoes.dll" ] && echo "  ok      BowsBeforeHoes ($BBH_DIR)" || echo "  MISSING BowsBeforeHoes: mode bbh would be NOT ASSESSED"
  [ -f "$DW_DIR/DualWielder.dll" ] && echo "  ok      DualWielder ($DW_DIR)" || echo "  MISSING DualWielder: mode dualwielder would be NOT ASSESSED"
  [ -n "$SPID" ] && echo "  steam is running (pid $SPID)" || echo "  the Steam client is NOT running: it would refuse"
  [ -n "$(live_clients)" ] && echo "  a Valheim client is running: it would refuse" || echo "  no Valheim client is running"
  port_busy && echo "  UDP port $SPORT is in use: the mp modes would not start" || echo "  UDP port $SPORT is free"
  echo "(STABBY_DRY: nothing started)"; exit 0
fi

build_checks || exit 2
[ -n "$(live_clients)" ] && { echo "a Valheim client is already running (pid $(live_clients | tr '\n' ' ')): not starting another"; exit 3; }
[ -n "$SPID" ] || { echo "the Steam client is not running: start Steam first (the game logs in through it)"; exit 3; }
[ -n "$DISP" ] || { echo "no X display (set STABBY_AUTOTEST_DISPLAY)"; exit 3; }
for f in "$PACKZIP" "$FAKEHOME_SH" "$GAME/valheim.x86_64"; do [ -e "$f" ] || { echo "missing $f"; exit 2; }; done
mkdir -p "$RESULTS" "$BASE"
ln -sfn "$RESULTS" "$BASE/latest"

# ---- the BepInEx pack (unpacked once)
if [ ! -f "$PACK/BepInExPack_Valheim/BepInEx/core/BepInEx.Preloader.dll" ]; then
  rm -rf "${PACK:?}"; mkdir -p "$PACK"
  (cd "$PACK" && unzip -q -o "$PACKZIP") || { echo "cannot unpack $PACKZIP"; exit 2; }
fi
DOORSTOP="$PACK/BepInExPack_Valheim/doorstop_libs"
# shellcheck source=/dev/null
source "$FAKEHOME_SH"

CLIENT_PID=""
SERVER_PID=""
stop_server() {
  [ -n "$SERVER_PID" ] || return 0
  if kill -0 "$SERVER_PID" 2>/dev/null; then
    kill -TERM "$SERVER_PID" 2>/dev/null          # the launcher execs the server, so this is the server itself
    for _ in $(seq 1 60); do kill -0 "$SERVER_PID" 2>/dev/null || break; sleep 1; done
    if kill -0 "$SERVER_PID" 2>/dev/null; then
      echo "  server still up 60 s after SIGTERM: killing it and dropping its (throwaway) saves"
      kill -9 "$SERVER_PID" 2>/dev/null
      rm -rf "${SSAVES:?}"
    fi
  fi
  wait "$SERVER_PID" 2>/dev/null
  SERVER_PID=""
}
cleanup() {
  [ -n "$CLIENT_PID" ] && kill -TERM "$CLIENT_PID" 2>/dev/null
  stop_server
}
trap cleanup EXIT
trap 'exit 130' INT TERM

new_profile() {  # $1 = profile folder
  rm -rf "${1:?}"
  mkdir -p "$1/BepInEx/plugins" "$1/BepInEx/patchers" "$1/BepInEx/config"
  cp -r "$PACK/BepInExPack_Valheim/BepInEx/core" "$1/BepInEx/"
  cp "$PACK/BepInExPack_Valheim/BepInEx/config/BepInEx.cfg" "$1/BepInEx/config/"
}

add_stabby() {  # $1 = profile folder
  mkdir -p "$1/BepInEx/plugins/Wubarrk-StabbyMcStabface"
  cp "$MOD_DLL" "$1/BepInEx/plugins/Wubarrk-StabbyMcStabface/StabbyMcStabface.dll"
}

# a check made by this script, in the same files as the driver's
runner_result() {  # $1 out, $2 verdict, $3 name, $4 detail
  printf '%s\trunner\t%s\t%s\n' "$2" "$3" "$4" >> "$1/results.tsv"
  printf '%s  runner  %s: %s\n' "$2" "$3" "$4" >> "$1/results.txt"
}

start_server() {  # $1 out, $2 = with Stabby (1/0), $3 mode
  local out="$1" log="$1/server-console.log"
  [ -x "$SERVERGAME/valheim_server.x86_64" ] || { echo "no dedicated server at $SERVERGAME" > "$out/server-why.txt"; return 1; }
  [ -f "$SERVER_SH" ] || { echo "missing $SERVER_SH" > "$out/server-why.txt"; return 1; }
  port_busy && { echo "UDP port $SPORT is already in use" > "$out/server-why.txt"; return 1; }
  new_profile "$SPROFILE"
  [ "$2" = 1 ] && add_stabby "$SPROFILE"
  # both ends have DualWielder, so its own version check lets the client in
  [ "$3" = dualwielder ] && cp -r "$DW_DIR" "$SPROFILE/BepInEx/plugins/"
  if [ "$3" = mp-live ] || [ "$3" = dualwielder ]; then
    # distinctive server values the client must take over (the client's own are 0.8 and 0.5)
    printf '[03 Balance]\n\nOff Hand Damage = 0.6\n\n[05 Bows And Crossbows]\n\nBow Draw Time = 0.75\n' \
      > "$SPROFILE/BepInEx/config/wubarrk.stabbymcstabface.cfg"
  fi
  rm -rf "${SHOME:?}"
  mkdir -p "$SSAVES"
  : > "$log"
  env GAME="$SERVERGAME" PROFILE="$SPROFILE" SAVES="$SSAVES" DOORSTOP="$DOORSTOP" LOG="$log" FAKEHOME="$SHOME" NAME=StabbyAutoTest \
      PORT="$SPORT" WORLD=StabbyAutoTestDedi PASSWORD="$SPASS" sh "$SERVER_SH" &
  SERVER_PID=$!
  echo "  server started (pid $SERVER_PID); waiting for it (a new world takes a few minutes)"
  for _ in $(seq 1 120); do
    sleep 5
    kill -0 "$SERVER_PID" 2>/dev/null || { echo "the server exited early (see server-console.log)" > "$out/server-why.txt"; return 1; }
    if grep -q -E "Game server connected|Opened Steam server" "$log" 2>/dev/null; then echo "  server up"; sleep 20; return 0; fi
  done
  echo "the server world never came up within 600 s" > "$out/server-why.txt"
  return 1
}

SUMMARY=()
run_mode() {
  local mode="$1" out="$RESULTS/$1" limit mp=0 server_mod=1 client_mod=1 no_server=""
  mkdir -p "$out"
  echo
  echo "================ mode $mode"
  case "$mode" in
    sp) limit=2700 ;;      # last full run 840 s without the claim phases; with them about 1500 s
    control) limit=900 ;;
    bbh) limit=900 ;;
    dualwielder) limit=900; mp=1 ;;
    mp-live) limit=900; mp=1 ;;
    mp-noserver) limit=900; mp=1; server_mod=0 ;;
    mp-noclient) limit=900; mp=1; client_mod=0 ;;
  esac
  limit="${STABBY_AUTOTEST_TIMEOUT:-$limit}"
  [ "$mode" = control ] && client_mod=0

  skip() { echo "NOT ASSESSED: $1"; echo "$1" > "$out/why.txt"; SUMMARY+=("$mode|NOT ASSESSED|0 pass, 0 fail, 0 not assessed: $1"); }
  [ "$mode" = bbh ] && [ ! -f "$BBH_DIR/BowsBeforeHoes.dll" ] && { skip "no BowsBeforeHoes.dll in $BBH_DIR (set STABBY_AUTOTEST_BBH)"; return; }
  [ "$mode" = dualwielder ] && [ ! -f "$DW_DIR/DualWielder.dll" ] && { skip "no DualWielder.dll in $DW_DIR (set STABBY_AUTOTEST_DUALWIELDER)"; return; }
  [ -n "$(live_clients)" ] && { skip "a Valheim client is running (not this script's): not starting another"; return; }

  new_profile "$PROFILE"
  mkdir -p "$PROFILE/BepInEx/plugins/StabbyAutoTest"
  cp "$DRIVER_DLL" "$PROFILE/BepInEx/plugins/StabbyAutoTest/"
  [ "$client_mod" = 1 ] && add_stabby "$PROFILE"
  [ "$mode" = bbh ] && cp -r "$BBH_DIR" "$PROFILE/BepInEx/plugins/"
  [ "$mode" = dualwielder ] && cp -r "$DW_DIR" "$PROFILE/BepInEx/plugins/"
  find "$PROFILE/BepInEx/plugins" -name '*.dll' -exec md5sum {} + | sed "s|$PROFILE/BepInEx/plugins/||" | tee "$out/dlls.md5"

  rm -rf "${CLIENTHOME:?}"
  fake_home "$CLIENTHOME"
  local savedata="$CLIENTHOME/.config/unity3d/IronGate/Valheim"

  if [ "$mp" = 1 ]; then
    if ! start_server "$out" "$server_mod" "$mode"; then
      local why; why="$(cat "$out/server-why.txt" 2>/dev/null)"
      stop_server
      # dualwielder has checks that need no server: run those, and report the join as not assessed
      if [ "$mode" = dualwielder ]; then mp=0; no_server="$why"
      else skip "no test server: $why"; return; fi
    fi
  fi

  rm -f "$out/done.txt" "$out/toggle.request"   # a stale flag would end the wait at once (DDPlaytest)
  (
    cd "$GAME" || exit 1
    unset WAYLAND_DISPLAY
    export DISPLAY="$DISP"
    [ -n "$XAUTH" ] && export XAUTHORITY="$XAUTH"
    export STABBY_AUTOTEST_OUT="$out" STABBY_AUTOTEST_MODE="$mode" STABBY_AUTOTEST_TIMEOUT="$limit"
    export STABBY_AUTOTEST_PORT="$SPORT" STABBY_AUTOTEST_PASSWORD="$SPASS" STABBY_AUTOTEST_SERVER="$mp"
    export DOORSTOP_ENABLED=1 DOORSTOP_TARGET_ASSEMBLY="$PROFILE/BepInEx/core/BepInEx.Preloader.dll"
    export LD_LIBRARY_PATH="$DOORSTOP:${LD_LIBRARY_PATH:-}" LD_PRELOAD="libdoorstop_x64.so${LD_PRELOAD:+:$LD_PRELOAD}" SteamAppId=892970
    fake_home_env
    exec ./valheim.x86_64 -screen-fullscreen 0 -screen-width 1280 -screen-height 720 > "$out/game.out" 2>&1 < /dev/null
  ) &
  CLIENT_PID=$!
  echo "game started (pid $CLIENT_PID); waiting for $out/done.txt (up to $((limit + 180)) s)"

  local end=$((SECONDS + limit + 180)) started=$SECONDS done_at="" toggled="" gp
  echo "t_s,rss_kb" > "$out/mem.csv"
  while kill -0 "$CLIENT_PID" 2>/dev/null && [ $SECONDS -lt $end ]; do
    gp="$(live_clients | head -1)"
    [ -n "$gp" ] && echo "$((SECONDS - started)),$(awk '/^VmRSS:/{print $2}' "/proc/$gp/status" 2>/dev/null)" >> "$out/mem.csv"
    # mp-live: the driver asks for the server to turn a rule off while it is connected
    if [ "$mode" = mp-live ] && [ -z "$toggled" ] && [ -f "$out/toggle.request" ]; then
      toggled=1
      local scfg="$SPROFILE/BepInEx/config/wubarrk.stabbymcstabface.cfg"
      if grep -q '^Dual Wield Two Handed = true' "$scfg" 2>/dev/null; then
        sed 's/^Dual Wield Two Handed = true\r\?$/Dual Wield Two Handed = false/' "$scfg" > "$out/server-cfg-toggled.cfg"
        cat "$out/server-cfg-toggled.cfg" > "$scfg"      # written in place, as an editor would: the mod watches the file
        echo "  server cfg: Dual Wield Two Handed = false"
      else
        runner_result "$out" "NOT ASSESSED" "edit the server's cfg" "no 'Dual Wield Two Handed = true' line in $scfg"
      fi
    fi
    if [ -f "$out/done.txt" ] && [ -z "$done_at" ]; then done_at=$SECONDS; echo "results written; letting the game log out and quit"; fi
    if [ -n "$done_at" ] && [ $((SECONDS - done_at)) -gt 120 ]; then echo "the game did not quit 120 s after its results: stopping it"; break; fi
    sleep 2
  done
  if kill -0 "$CLIENT_PID" 2>/dev/null; then
    [ -z "$done_at" ] && echo "no results after $((limit + 180)) s: stopping the game"
    kill -TERM "$CLIENT_PID" 2>/dev/null
    sleep 10
    kill -9 "$CLIENT_PID" 2>/dev/null
  fi
  wait "$CLIENT_PID" 2>/dev/null
  CLIENT_PID=""
  for _ in 1 2 3 4 5 6; do [ -z "$(live_clients)" ] && break; sleep 5; done

  cp -p "$PROFILE/BepInEx/LogOutput.log" "$out/" 2>/dev/null
  cp -p "$savedata/Player.log" "$out/" 2>/dev/null
  fake_home_verdict | tee "$out/prefs-check.txt"
  touch "$out/results.tsv" "$out/results.txt"

  [ -n "$no_server" ] && runner_result "$out" "NOT ASSESSED" "[D12.1] join a server beside DualWielder" "no test server: $no_server"

  if [ "$mp" = 1 ]; then
    stop_server
    cp -p "$SPROFILE/BepInEx/LogOutput.log" "$out/server-LogOutput.log" 2>/dev/null
    local slog="$out/server-console.log" blog="$out/server-LogOutput.log"
    if [ ! -f "$blog" ]; then runner_result "$out" "NOT ASSESSED" "server log" "the server wrote no BepInEx log"
    else
      case "$mode" in
        dualwielder)
          if grep -q "Received StabbyMcStabface version" "$blog" "$slog" 2>/dev/null; then runner_result "$out" PASS "[D12.1] server: received the client's Stabby version beside DualWielder" "found in the server log"
          elif grep -q $'^PASS\t.*the client takes the server' "$out/results.tsv" 2>/dev/null; then
            runner_result "$out" FAIL "[D12.1] server: received the client's Stabby version beside DualWielder" "the client joined, but no such line in the server log"
          else runner_result "$out" "NOT ASSESSED" "[D12.1] server: received the client's Stabby version beside DualWielder" "the client did not get in"; fi ;;
        mp-live)
          if grep -q "Received StabbyMcStabface version" "$blog" "$slog" 2>/dev/null; then runner_result "$out" PASS "server: received the client's Stabby version" "found in the server log"
          else runner_result "$out" FAIL "server: received the client's Stabby version" "no such line in the server log"; fi ;;
        mp-noclient)
          local line; line="$(grep -h "doesn't have the correct StabbyMcStabface version" "$blog" "$slog" 2>/dev/null | head -1)"
          if [ -n "$line" ]; then runner_result "$out" PASS "server: disconnected the client for lacking Stabby" "$line"
          else runner_result "$out" FAIL "server: disconnected the client for lacking Stabby" "no such line in the server log"; fi ;;
      esac
      if [ "$server_mod" = 1 ]; then
        local serr; serr="$(grep -a -E "\[(Error|Fatal)|Exception" "$blog" 2>/dev/null | grep -a -c "StabbyMcStabface")"
        if [ "${serr:-0}" -eq 0 ]; then runner_result "$out" PASS "server: no StabbyMcStabface error lines" "0"
        else runner_result "$out" FAIL "server: no StabbyMcStabface error lines" "$serr error line(s), see server-LogOutput.log"; fi
      fi
    fi
  fi

  echo "---- $(cat "$out/done.txt" 2>/dev/null || echo "NO done.txt: the run did not finish (see $out/driver.log, game.out)")"
  echo "---- FAIL and NOT ASSESSED lines ($out/results.txt has all)"
  grep -E $'^(FAIL|NOT ASSESSED)\t' "$out/results.tsv" | cut -c1-600
  echo "---- error lines in LogOutput.log (first 40)"
  grep -a -n -E "\[(Error|Fatal)|Exception|Feature Lost" "$out/LogOutput.log" 2>/dev/null | grep -v "RESULT" | head -40
  echo "---- screenshots: $(ls "$out/img" 2>/dev/null | wc -l) in $out/img"

  # ---- the verdict: FAIL > NOT ASSESSED > PASS; a step that did not run is never reported as passing
  local npass nfail nna nerr why="" v
  npass=$(grep -c $'^PASS\t' "$out/results.tsv")
  nfail=$(grep -c $'^FAIL\t' "$out/results.tsv")
  nna=$(grep -c $'^NOT ASSESSED\t' "$out/results.tsv")
  nerr=$(grep -a -E "\[(Error|Fatal)|Exception|Feature Lost" "$out/LogOutput.log" 2>/dev/null | grep -v -c "RESULT")
  [ -f "$out/done.txt" ] || why="no done.txt: the run never finished"
  grep -q "overall timeout" "$out/done.txt" 2>/dev/null && why="the run hit its overall timeout"
  [ -z "$why" ] && [ $((npass + nfail)) -eq 0 ] && why="0 checks reported a result"
  if [ "$nfail" -gt 0 ]; then v=FAIL; elif [ -n "$why" ] || [ "$nna" -gt 0 ]; then v="NOT ASSESSED"; else v=PASS; fi
  local line="$npass pass, $nfail fail, $nna not assessed of $((npass + nfail + nna)) checks; ${nerr:-0} error lines in LogOutput.log${why:+; $why}"
  echo "==== mode $mode: $v  ($line)"
  echo "VERDICT: $v" >> "$out/results.txt"
  SUMMARY+=("$mode|$v|$line")
}

for m in $MODES; do run_mode "$m"; done

# ---- the whole run
{
  echo
  echo "================ summary ($STAMP): StabbyMcStabface $(md5sum "$MOD_DLL" | cut -c1-8)"
  worst=PASS
  for s in "${SUMMARY[@]}"; do
    IFS='|' read -r m v line <<< "$s"
    echo "  $v  $m: $line"
    [ "$v" = FAIL ] && worst=FAIL
    [ "$v" = "NOT ASSESSED" ] && [ "$worst" != FAIL ] && worst="NOT ASSESSED"
  done
  for m in $ALL_MODES; do
    case " $MODES " in *" $m "*) ;; *) echo "  NOT ASSESSED  $m: not run in this invocation"; [ "$worst" != FAIL ] && worst="NOT ASSESSED" ;; esac
  done
  cat <<'EOF'
  Outside this test, NOT ASSESSED whatever the verdict above says:
    - how it looks (poses, hands, back): the screenshots must be looked at by a person
    - what OTHER players see (left item, back joints, animations): needs a second client
    - a gamepad (build-mode Use stays vanilla there); physical keys (presses are injected at ZInput)
    - a client with a DIFFERENT Stabby version being refused; an admin's in-game change; a non-admin's change being refused
    - a player-hosted (listen) server; other mods' interplay (QoLoLoL slots, The Wastes cores, Magic Lanterns)
    - build, refcheck, PDB match and the headless server smoke (tools/server-smoke.sh)
EOF
  echo "==== VERDICT: $worst"
  echo "all output: $RESULTS (latest: $BASE/latest)"
} | tee "$RESULTS/summary.txt"

case "$(sed -n 's/^==== VERDICT: //p' "$RESULTS/summary.txt")" in PASS) exit 0 ;; FAIL) exit 1 ;; *) exit 4 ;; esac
