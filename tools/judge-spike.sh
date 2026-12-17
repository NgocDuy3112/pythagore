#!/usr/bin/env bash
# Spike judge — chứng minh sandbox Docker/Podman chấm AC/WA/TLE/MLE/RE/CE cho 3 ngôn ngữ.
# Tham khảo cho Phase 5 (docs/judge.md) — KHÔNG phải code production.
set -u

IMAGE="pythagore-judge:spike"
TIME_LIMIT=2
MEMORY_MB=512
SCRIPT_DIR=$(cd "$(dirname "$0")" && pwd)

RUNTIME=""
for candidate in docker podman; do
  if command -v "$candidate" >/dev/null 2>&1; then RUNTIME="$candidate"; break; fi
done
[ -z "$RUNTIME" ] && { echo "Cần docker hoặc podman"; exit 1; }

if ! "$RUNTIME" image inspect "$IMAGE" >/dev/null 2>&1; then
  echo ">> Build image $IMAGE ..."
  "$RUNTIME" build -t "$IMAGE" "$SCRIPT_DIR/judge-image" >/dev/null || exit 1
fi

PASS=0
FAIL=0

# source_for <lang> <case> — full source cho từng (ngôn ngữ, ca)
source_for() {
  case "$1:$2" in
    cpp:AC)  echo '#include<iostream>
int main(){int a,b;std::cin>>a>>b;std::cout<<a+b<<std::endl;}' ;;
    cpp:WA)  echo '#include<iostream>
int main(){int a,b;std::cin>>a>>b;std::cout<<a+b+1<<std::endl;}' ;;
    cpp:TLE) echo 'int main(){while(1);}' ;;
    cpp:RE)  echo 'int main(){int*p=nullptr;*p=1;}' ;;
    cpp:CE)  echo 'int main( {return 0;}' ;;

    pas:AC)  cat <<'EOF'
program ok;
var a, b: integer;
begin
  readln(a, b);
  writeln(a + b);
end.
EOF
      ;;
    pas:WA)  cat <<'EOF'
program w;
var a, b: integer;
begin
  readln(a, b);
  writeln(a + b + 1);
end.
EOF
      ;;
    pas:TLE) cat <<'EOF'
program t;
begin
  while true do ;
end.
EOF
      ;;
    pas:RE)  cat <<'EOF'
program r;
var y, x: integer;
begin
  readln(y);
  x := 1 div (y - 3);   { y=3 từ input → chia cho 0 lúc runtime }
  writeln(x);
end.
EOF
      ;;
    pas:CE)  printf 'program c;\nbegin\n  writeln(\n' ;;

    py:AC)   printf 'a, b = map(int, input().split())\nprint(a + b)\n' ;;
    py:WA)   printf 'a, b = map(int, input().split())\nprint(a + b + 1)\n' ;;
    py:TLE)  echo 'while True: pass' ;;
    py:RE)   echo 'raise SystemExit(3)' ;;
    py:CE)   echo 'def broken(:' ;;
    py:MLE)  cat <<'EOF'
import sys
data = bytearray(800 * 1024 * 1024)  # vượt --memory=512m → cgroup OOM kill
sys.stdout.write('ok')
EOF
      ;;
    *) echo "case không hỗ trợ: $1:$2" >&2; return 1 ;;
  esac
}

filename_for() { case "$1" in cpp) echo main.cpp;; pas) echo main.pas;; py) echo main.py;; esac; }

compile_cmd_for() {
  case "$1" in
    cpp) echo 'g++ -O2 -std=c++17 -o main main.cpp 2>cerr' ;;
    pas) echo 'fpc -O2 main.pas 2>cerr' ;;
    py)  echo 'python3 -m py_compile main.py 2>cerr' ;;
  esac
}

run_cmd_for() { case "$1" in cpp|pas) echo './main';; py) echo 'python3 main.py';; esac; }

run_case() {
  local lang=$1 case=$2
  local dir
  # temp dir dưới repo (podman VM chỉ share /Users)
  dir=$(mktemp -d "$SCRIPT_DIR/.spike-XXXXXX")
  chmod 777 "$dir"

  source_for "$lang" "$case" > "$dir/$(filename_for "$lang")"
  printf '3 4\n' > "$dir/input"
  printf '7\n' > "$dir/expected"

  # timeout mặc định SIGTERM → TLE=124; OOM-kill (SIGKILL từ kernel) → 137
  local inner="if $(compile_cmd_for "$lang"); then timeout ${TIME_LIMIT}s $(run_cmd_for "$lang") < input > out 2> err; echo RUN_EXIT:\$?; else echo COMPILE_FAILED; fi"

  local raw verdict
  raw=$("$RUNTIME" run --rm \
      --network=none \
      --memory="${MEMORY_MB}m" --cpus=1 --pids-limit=64 \
      --read-only --tmpfs /tmp:rw,noexec,nosuid \
      --cap-drop ALL --security-opt no-new-privileges \
      --user nobody -e HOME=/tmp \
      -v "$dir:/work" -w /work \
      "$IMAGE" sh -c "$inner" 2>&1)

  if echo "$raw" | grep -q COMPILE_FAILED; then
    verdict="CE"
  else
    local code
    code=$(echo "$raw" | grep -o 'RUN_EXIT:[0-9]*' | tail -1); code=${code#RUN_EXIT:}
    case "$code" in
      0)
        if diff -q "$dir/out" "$dir/expected" >/dev/null 2>&1; then verdict="AC"; else verdict="WA"; fi ;;
      124) verdict="TLE" ;;
      137) verdict="MLE" ;;
      "")  verdict="RE?" ;;
      *)   verdict="RE" ;;
    esac
  fi

  if [ "$verdict" = "$case" ]; then
    printf '  ✓ %-4s %-3s → %s\n' "$lang" "$case" "$verdict"
    PASS=$((PASS + 1))
  else
    printf '  ✗ %-4s %-3s → %s (mong đợi %s) | %s\n' "$lang" "$case" "$verdict" "$case" "$(echo "$raw" | tr '\n' ' ' | head -c 200)"
    FAIL=$((FAIL + 1))
  fi

  rm -rf "$dir"
}

echo ">> Judge spike: image=$IMAGE runtime=$RUNTIME limit=${TIME_LIMIT}s memory=${MEMORY_MB}MB"
for lang in cpp pas py; do
  for case in AC WA TLE RE CE; do
    run_case "$lang" "$case"
  done
done
run_case py MLE

echo ">> Kết quả: $PASS pass, $FAIL fail"
exit "$FAIL"
