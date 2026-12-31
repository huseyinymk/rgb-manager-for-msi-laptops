# Security

## Supported versions

Only the newest [release](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/releases/latest) gets fixes.

## Report a weakness

Please do not open a public issue for it. Report it in private with
[GitHub's form](https://github.com/huseyinymk/rgb-manager-for-msi-laptops/security/advisories/new), or write to
[huseyin@yamakoglu.com](mailto:huseyin@yamakoglu.com). Say:

- the version of the app (Settings › About) and your system;
- the steps that show it;
- what somebody could do with it.

No fixed time for an answer can be promised. The changelog names the release that has the fix, and you, if you wish.

## What counts

For example:

- a package, a profile or a picture that runs code or writes outside the app's own folders when it is imported;
- a user of the computer without administrator rights who can give your app commands, or gains rights through it;
- anything the app sends that [the privacy page](docs/guides/privacy.md) does not name.

A weakness of Windows, of a library or of another program belongs to its own maker; if the app makes it reachable, it
counts here too. A warning of Windows or of an antivirus program about the download is not a weakness by itself: the
app is not signed yet. The SHA-256 that GitHub shows beside each file of a release lets you check that yours is the one
that was published. That GitHub built it from the code of this repository, and nobody else, GitHub itself confirms with
its [command](https://cli.github.com/):

```
gh attestation verify rgb-manager-for-msi-laptops_windows.exe -R huseyinymk/rgb-manager-for-msi-laptops
```
