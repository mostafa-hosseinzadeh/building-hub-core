# Windows package smoke test

R-0022 AC-1, plan step 1.7b: the Windows package on a real IIS site with an empty SQL Server database. Run by hand before each minor release, following [deploy/windows/README.md](../../deploy/windows/README.md); add a row per run. Until claims (M4) and statements (M5) exist, the test goes up to sign-in.

## Steps

1. Install the package on an empty site and database with the deploy tool (`buildinghub-deploy ... deploy`), with `Database:MigrateOnStartup=true`.
2. The first visit shows the "Updating" page, then the installation wizard.
3. Complete the wizard; sign in as the administrator with TOTP.
4. Create a building, open its settings and add an apartment.
5. `GET /api/buildinghub/v1/system/info` reports the package's version; `/health/ready` answers 200.
6. As the administrator, `GET /api/buildinghub/v1/system/jobs` lists the jobs with mode `Manual` and profile `SharedHosting`; `POST system/jobs/SubscriptionCheck/run` succeeds.
7. Recycle the application pool; the site comes back on the next visit and nothing is lost.
8. Deploy the next package (or the same one rebuilt with a higher version) with the deploy tool: only changed files are sent, `App_Data` and `appsettings.Production.json` stay, the tool ends with "Done" and exit code 0. Then deploy the first package again (rollback) the same way (plan step 1.8).
9. From M4 and M5 on: a claim approval and a statement image (the rest of AC-1).

## Runs

| Date | Version | Host (IIS, SQL Server version) | Steps passed | Notes | By |
| --- | --- | --- | --- | --- | --- |
| — | — | — | — | Not run yet: needs an IIS host, run by the project owner | — |
