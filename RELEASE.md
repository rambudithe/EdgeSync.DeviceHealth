# DeviceHealth 1.0.0 release checklist

1. Run `bash verify.sh` from a clean checkout and confirm the Verify workflow passes on main.
2. Review package ownership, README, repository URL and reuse terms. This build has no declared license.
3. Choose one publishing method. For manual publication, sign in to NuGet.org as ram.budithe and upload the .nupkg from packages. For automated publication, configure the GitHub environment nuget and NuGet trusted publishing for rambudithe/EdgeSync.DeviceHealth, workflow publish.yml, environment nuget. A push of a matching version tag starts the workflow. Never tag to publish a version already uploaded manually.
4. Verify a clean installation from NuGet.org and run the README example after indexing. Record the package URL and CI run. Use a new version for any subsequent change.
