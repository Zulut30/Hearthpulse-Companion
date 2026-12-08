#!/usr/bin/env bash
# CI: which jobs the push or pull request needs, as step outputs.
#   run=false    every changed file is documentation or agent material (docs/, *.md, .claude/, .agents/, the skill
#                checks, the Twitch extension): the .NET jobs end green in seconds. The script job (skill, pool and
#                Twitch checks) reads those files and always runs.
#   visual=false no changed file reaches the rendered frames: nothing under src/, tests/visual/, tools/visual/,
#                .github/ or a build file at the root (a test-, tool- or server-only change).
# Both stay true whenever the change set is unknown (manual run, new branch, force-push). A push skips only on top of a
# commit the same workflow passed on (ci.yml or macos.yml, from GITHUB_WORKFLOW_REF): otherwise a skipped push over a
# red commit would turn CI green (and the commit before may still be running: run). Needs BEFORE (push) or BASE_SHA
# (pull request), GH_TOKEN with actions: read.
set -u
case "${GITHUB_EVENT_NAME:-}" in
  push) base="${BEFORE:-}" ;;
  pull_request) base="${BASE_SHA:-}" ;;
  *) base="" ;;
esac
docs='^docs/|\.md$|^\.claude/|^\.agents/|^tools/skill_checks/|^twitch-extension/'
rendered='^src/|^tests/visual/|^tools/visual/|^\.github/|^[^/]+$'
run=true
visual=true
if [ -n "$base" ] && ! [[ "$base" =~ ^0+$ ]] && git fetch --no-tags --depth=1 -q origin "$base" 2>/dev/null &&
   files=$(git diff --name-only FETCH_HEAD HEAD) && [ -n "$files" ]; then
  only_docs=false
  unseen=false
  grep -qvE "$docs" <<< "$files" || only_docs=true
  grep -vE '\.md$' <<< "$files" | grep -qE "$rendered" || unseen=true
  if [ "$only_docs" = true ] || [ "$unseen" = true ]; then
    passed=0
    if [ "$GITHUB_EVENT_NAME" = "pull_request" ]; then
      passed=1
    else
      workflow=${GITHUB_WORKFLOW_REF%@*}
      workflow=${workflow##*/}
      passed=$(gh api "repos/$GITHUB_REPOSITORY/actions/workflows/${workflow:-ci.yml}/runs?head_sha=$base&status=success" \
        --jq '.total_count' 2>/dev/null || echo 0)
    fi
    if [ "${passed:-0}" -gt 0 ]; then
      visual=false
      if [ "$only_docs" = true ]; then
        run=false
        echo "Only documentation changed on top of a green commit: the .NET build and tests are skipped."
      else
        echo "Nothing the visual baselines render changed on top of a green commit: the visual baselines are skipped."
      fi
    else
      echo "CI has not passed on $base: everything runs."
    fi
  fi
fi
echo "run=$run" >> "$GITHUB_OUTPUT"
echo "visual=$visual" >> "$GITHUB_OUTPUT"
