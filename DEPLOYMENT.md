# Deploy the synthetic demo

The Docker image contains the .NET API, built React bundle, SQLite native driver, and local OCR dependencies. Render can run this image as a free Docker web service. Render's free filesystem is ephemeral, and a free instance can sleep. Workspace state can disappear on restart or redeploy. Export before ending a demo when you want to keep its results. [Render Docker hosting](https://render.com/hosting/docker) · [Render persistent disks](https://render.com/docs/disks)

## Render

1. Publish this source to the competition's public GitHub repository.
2. In Render, create a Blueprint for that repository and confirm it reads `render.yaml`. The free service uses port 8080 and probes `/health`.
3. Open the assigned HTTPS URL. Load a sample, approve it, check the patient timeline, and download CSV and FHIR files. Confirm an independent browser workspace sees only its own reports.
4. Record the actual public URL and observed verification in the evidence pack.

The container uses `/data` for SQLite and demo cookie keys. A private self-hosted deployment can mount a persistent volume there. Keep the public service on synthetic data. The client pilot controls are described in [the HMIS guide](HEALTHCARE_AND_HMIS.md).

## Windows release

When using the Windows x64 release archive, extract it to a writable folder and run `Start-ReportRelay.cmd`. Open [http://127.0.0.1:5077](http://127.0.0.1:5077). It contains the Windows .NET runtime, Node, the built app, fixture images, and OCR packages. Close the console to stop the service. The packaged workspace directory is `data\` beside the launcher.
