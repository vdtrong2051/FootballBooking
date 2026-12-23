#!/usr/bin/env bash
# Vercel "Ignored Build Step": exit 0 skips the build, exit 1 builds.
previous="${VERCEL_GIT_PREVIOUS_SHA:-}"
# First deploy, or a manual redeploy (for example after changing BACKEND_URL): always build.
if [ -z "$previous" ] || [ "$previous" = "${VERCEL_GIT_COMMIT_SHA:-}" ]; then exit 1; fi

web=src/FootballBooking.Web
# Any git error (commit missing from the shallow clone) also builds.
git diff --quiet "$previous" HEAD -- package.json package-lock.json vercel.json \
  scripts/vercel-output.mjs scripts/vercel-ignore-build.sh \
  "$web/Scripts" "$web/Styles" "$web/Views" "$web/Areas" "$web/ViewModels" "$web/wwwroot" \
  && exit 0
exit 1
