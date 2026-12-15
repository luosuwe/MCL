# Code signing status

Current builds are **unsigned**. Windows SmartScreen may show an "unrecognized app"
warning on first run until a binary has a trusted signature and reputation.

## Build-time signing support

`scripts/build.ps1` supports Authenticode signing when a trusted code-signing
certificate is available:

```powershell
.\scripts\build.ps1 -PfxPath "C:\keys\codesign.pfx" -PfxPassword "PFX-password"
# or a certificate in Cert:\CurrentUser\My
.\scripts\build.ps1 -CertThumbprint "THUMBPRINT"
```

Self-signed certificates do not change SmartScreen behavior and are not a
substitute for a publicly trusted code-signing certificate.

## Free open-source route: SignPath Foundation

MCL is MIT-licensed and has CI in `.github/workflows/build.yml` which produces
the unsigned `MCL.exe` artifact. An application to
[SignPath Foundation](https://signpath.org/apply) still requires:

- a public repository (done: https://github.com/luosuwe/MCL) and OSI-approved license;
- official homepage and download URLs;
- maintainer identity/contact and acceptance of the SignPath Foundation Code of Conduct;
- evidence of project reputation/usage;
- SignPath review and approval.

After approval, the SignPath signing action is added to the GitHub Actions
workflow and the signed artifact is published. Signing is performed on
SignPath's HSM; no private key is stored in this repository.
