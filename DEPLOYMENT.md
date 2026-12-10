# Deploy the synthetic demo

The Docker image contains the .NET API, built React bundle, SQLite native driver, and local OCR dependencies. Render can run this image as a free Docker web service. Render's free filesystem is ephemeral, and a free instance can sleep. Workspace state can disappear on restart or redeploy. Export before ending a demo when you want to keep its results. [Render Docker hosting](https://render.com/hosting/docker) · [Render persistent disks](https://render.com/docs/disks)

## Render

The [public demo](https://reportrelay.onrender.com/) runs on a Free Docker web service sourced from the public GitHub repository's `main` branch. It sets `PORT=8080` and `Relay__SecureCookie=true` and probes `/health`.

To reproduce it, create a Free Docker Web Service from the public repository URL with those settings. Deploy manually when updating a public repository URL service. If using a connected Git provider to create a Blueprint, `render.yaml` specifies the same configuration. [Render deployment behavior](https://render.com/docs/deploys)

To enable the synthetic CBC draft demo on this service, set `Relay__HostedHmisDemoHost=reportrelay.onrender.com` with secure cookies enabled. Deploy the verified commit, then check `/health`, open and approve a bundled non-CBC sample, and complete the synthetic CBC fill, explicit Save, and reload from **HMIS exchange**. The Docker release keeps the draft API disabled when the hosted setting is absent.

The container uses `/data` for SQLite and demo cookie keys. A private self-hosted deployment can mount a persistent volume there. Keep the public service on synthetic data. The client pilot controls are described in [the HMIS guide](HEALTHCARE_AND_HMIS.md).

## Windows release

When using the Windows x64 release archive, extract it to a writable folder and run `Start-ReportRelay.cmd`. Open [http://127.0.0.1:5077](http://127.0.0.1:5077). It contains the Windows .NET runtime, Node, the built app, fixture images, and OCR packages. Close the console to stop the service. The packaged workspace directory is `data\` beside the launcher.
