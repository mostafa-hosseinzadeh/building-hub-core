# Contributing to BuildingHub Core

Thank you for helping. Please read [AGENTS.md](AGENTS.md) first: its rules apply to people and agents alike.

## Developer Certificate of Origin

We use the [Developer Certificate of Origin 1.1](https://developercertificate.org/) instead of a contributor licence agreement. By signing off a commit you certify that you wrote it, or otherwise have the right to submit it under the project's licence (AGPL-3.0-only).

Sign off every commit:

```sh
git commit -s -m "feat(payments): approve a claim with a corrected amount"
```

This adds a `Signed-off-by: Your Name <your-email>` line. `./build/ci.sh` rejects commits without it.

Never copy code from proprietary or incompatibly licensed sources into this repository.

## Workflow

1. Find or write the requirement in `requirements/`.
2. Create a branch `<type>/<requirement>-<short-title>`, for example `feature/R-0010-claim-review`.
3. Install the pre-push hook once per clone: `git config core.hooksPath build/hooks`. It runs `./build/ci.sh --fast`.
4. Keep the branch short-lived (at most three days) and run `./build/ci.sh` before opening a pull request.
5. Use [Conventional Commits](https://www.conventionalcommits.org/) for the pull request title; it becomes the squashed commit message. Add `Refs: R-xxxx` as a trailer.
6. Paste the ci.sh summary and the commit SHA it ran on into the pull request description.

## Reporting security problems

See [SECURITY.md](SECURITY.md). Do not open public issues for vulnerabilities.
