# Releasing

## Publish a version

1. Check that `main` is green.
2. Create and push a tag. Use [semantic versioning](https://semver.org).

   ```shell
   git tag -a v1.0.0 -m "First release"
   ```

   ```shell
   git push origin v1.0.0
   ```

3. Follow the **Release** workflow. It publishes five images only if every check passes.

If it fails, fix the problem and use the **next** version. Never move a tag: the same version would then mean
two different things.

## Run a published version

Nothing is built, so only the `deploy` folder is needed. In Bash, replacing `<owner>`:

```shell
IMAGE_PREFIX=ghcr.io/<owner>/helloworld.distributed IMAGE_TAG=1.0.0 docker compose -f deploy/compose.yaml --profile services up --no-build --detach --wait
```

To go back to an older version, run the same command with its number. Database changes are not undone, which
is why each migration must also work with the version before it.

## When the scan fails

The report names the package and the version that fixes it.

- **An Ubuntu package or .NET itself:** use a newer `aspnet` image in the `Dockerfile`.
- **One of our packages:** update it in `Directory.Packages.props`.

## Repository settings

A file cannot set these. Do it once, under **Settings**:

- **Rules:** require a pull request and the checks `build-and-test`, `end-to-end` and `containers` on `main`.
  Forbid changing or deleting `v*` tags.
- **Advanced Security:** turn on Dependabot alerts, secret scanning with push protection, CodeQL's
  default setup, and private vulnerability reporting.
- **Actions:** allow only actions pinned to a commit.
- **Packages:** after the first release, make each package public. New ones start private.
