#!/bin/sh
set -eu
# The compile loop resets positional arguments with set --.
case "${1:-}" in
  --offline) offline=yes ;;
  "") offline=no ;;
  *) echo "usage: sh test/native.sh [--offline]" >&2; exit 2 ;;
esac
cd "$(dirname "$0")/.."
# The Dock must never open the system Accessibility prompt on a card click.
if grep -R -E -q 'AXIsProcessTrustedWithOptions|kAXTrustedCheckOptionPrompt' native; then
  echo "native code must not trigger the Accessibility prompt" >&2
  exit 1
fi
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT
for pair in Fluid:Motion NoticeLayout:NoticeLayout BotIcon:Avatar ReplyText:Reply OutlineScale:Outline Grouping:Grouping RecentPages:RecentPages; do
  set --
  if [ "$pair" = Fluid:Motion ]; then set -- native/SurfacePath.swift; fi
  if [ "$pair" = ReplyText:Reply ]; then set -- native/ReplyCard.swift; fi
  swiftc "$@" "native/${pair%:*}.swift" "test/${pair#*:}Tests.swift" -o "$tmp/test"
  "$tmp/test"
done

swiftc native/PendingCard.swift native/QuestionRelay.swift test/CardTests.swift -o "$tmp/cards"
"$tmp/cards"

if [ "$offline" = yes ]; then
  echo "Offline suite complete"
  exit 0
fi

# Link the real windows and event handlers, replacing only the application
# entry point and preference domain. Keep all panels off screen.
sed -e '/^app.delegate = dock/,$d' \
    -e 's/let prefs = UserDefaults.standard/let prefs = UserDefaults(suiteName: "local.test.edge." + UUID().uuidString)!/' \
    native/main.swift > "$tmp/main.swift"
cat test/EdgeTests.swift test/ActivityTests.swift test/QuestionRoutingTests.swift >> "$tmp/main.swift"
set --
for file in native/*.swift; do
  if [ "$file" != native/main.swift ]; then set -- "$@" "$file"; fi
done
swiftc -swift-version 5 -target arm64-apple-macos13.0 "$@" "$tmp/main.swift" -o "$tmp/edge"
"$tmp/edge"
