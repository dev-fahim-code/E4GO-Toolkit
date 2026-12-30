# Security policy

## Supported versions

Only the latest release and the `main` branch get security fixes.

## Reporting a vulnerability

**Please do not report security problems in a public issue, pull request or discussion.**

1. Open the repository's **Security** tab and choose **Report a vulnerability**. Only you and the maintainer can see the report.
2. If that button is not there, open an issue that says only that you have a security report and need a private way to send
   it. Leave out every technical detail.

Please include:

- The E4GO version and Windows version.
- What an attacker needs (for example, a standard account on the same PC) and what they gain.
- Steps to reproduce. A small proof of concept helps.

Remove personal details such as user names, computer names, IP addresses and Wi-Fi passwords from anything you send.

## What is in scope

E4GO runs system tools, deletes files and can run with administrator rights, so these matter most:

- Running a command or program the user did not choose.
- Deleting or changing files outside what the confirmation describes.
- Gaining administrator rights, or acting on another user's account.
- Bypassing read-only mode or a confirmation.

The design and its known limits are described in the [README](README.md#safety-and-security).
