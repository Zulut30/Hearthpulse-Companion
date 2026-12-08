#!/usr/bin/env python3
"""Re-run a CI run whose jobs got no runner (.github/workflows/runner-retry.yml, on a finished ci.yml or macos.yml run).

GitHub sometimes hands out no runner for a job (macOS arm64 capacity, Dec 2026): the job waits about 15 min and ends
cancelled with no step and no runner, and the run goes red with nothing wrong in the code. When every job that did not
succeed is such a stall, this re-runs the failed jobs (`gh run rerun --failed`), up to MAX_ATTEMPTS attempts in all.
Left alone: a job that ran and failed or was cancelled while running (the code's, or a person's), a run someone already
re-ran, and a branch run a newer run of the same branch has replaced (a re-run would join its concurrency group and
cancel the newer one). Pushes to main never replace each other (ci.yml's concurrency group carries the commit).

    RUN_ID=<id> ATTEMPT=<n> GITHUB_REPOSITORY=<owner/repo> GH_TOKEN=... python3 -B -I .github/ci/runner_retry.py [--dry-run]
"""
import json
import os
import subprocess
import sys
from datetime import datetime

MAX_ATTEMPTS = 3  # the first run and two automatic re-runs
STALL_SECONDS = 14 * 60  # GitHub gives up on finding a runner after about 15 min


def seconds(start: str | None, end: str | None) -> float:
    if not start or not end:
        return 0.0
    parse = lambda text: datetime.fromisoformat(text.replace("Z", "+00:00"))
    return (parse(end) - parse(start)).total_seconds()


def stalled(job: dict) -> bool:
    """A job that waited for a runner until GitHub gave up: cancelled, no runner, no step, a long queue."""
    return (job.get("conclusion") == "cancelled" and not job.get("runner_name") and not job.get("steps")
            and seconds(job.get("created_at"), job.get("completed_at")) >= STALL_SECONDS)


def decide(run: dict, attempt: int, jobs: list[dict], newer: list[dict]) -> tuple[bool, str]:
    """(re-run?, why) for one finished attempt of a run."""
    if run.get("run_attempt") != attempt:
        return False, f"attempt {run.get('run_attempt')} already exists: someone re-ran it"
    bad = [job for job in jobs if job.get("conclusion") in ("failure", "cancelled", "timed_out", "startup_failure")]
    if not bad:
        return False, "no job failed"
    ran = [job["name"] for job in bad if not stalled(job)]
    if ran:
        return False, "these jobs ran and did not succeed, a re-run would hide them: " + ", ".join(ran)
    if attempt >= MAX_ATTEMPTS:
        return False, f"no runner again after {attempt} attempts: left red, re-run by hand"
    main_push = run.get("event") == "push" and run.get("head_branch") == "main"
    replaced = [r for r in newer if r.get("id", 0) > run.get("id", 0) and r.get("event") == run.get("event")]
    if replaced and not main_push:
        return False, f"run {replaced[0]['id']} of the same branch replaced it"
    return True, "no runner for: " + ", ".join(job["name"] for job in bad)


def gh(*args: str) -> str:
    return subprocess.run(["gh", *args], check=True, capture_output=True, text=True).stdout


def main(argv: list[str]) -> int:
    run_id, attempt, repository = os.environ.get("RUN_ID", ""), os.environ.get("ATTEMPT", ""), os.environ.get("GITHUB_REPOSITORY", "")
    if not run_id.isdigit() or not attempt.isdigit() or repository.count("/") != 1:
        print("RUN_ID, ATTEMPT (numbers) and GITHUB_REPOSITORY (owner/repo) are required")
        return 2
    run = json.loads(gh("api", f"repos/{repository}/actions/runs/{run_id}"))
    jobs = [job for page in json.loads(gh("api", "--paginate", "--slurp",
                                          f"repos/{repository}/actions/runs/{run_id}/attempts/{attempt}/jobs?per_page=100"))
            for job in page["jobs"]]
    newer = json.loads(gh("api", "-X", "GET", f"repos/{repository}/actions/workflows/{run['workflow_id']}/runs",
                          "-f", f"branch={run['head_branch']}", "-f", "per_page=10"))["workflow_runs"]
    rerun, why = decide(run, int(attempt), jobs, newer)
    print(f"{run.get('name')} run {run_id} attempt {attempt}: {'re-run' if rerun else 'left as it is'} - {why}")
    if rerun and "--dry-run" not in argv:
        gh("run", "rerun", run_id, "--failed", "--repo", repository)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
