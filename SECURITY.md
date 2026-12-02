# Security policy

## Reporting a vulnerability

Please report vulnerabilities privately using **Report a vulnerability** on this repository's **Security** tab. Don't open a public issue for them.

Include what you found, the steps to reproduce it, the Lectern version or commit, and the impact you expect. You'll get a reply as soon as possible, and a fix will be released before the details are made public.

## Supported versions

Only the latest release gets security fixes.

## Scope

Things that matter most for a self-hosted read-later app:

- Reading or changing another user's data
- Server-side request forgery: making the fetcher reach private addresses while `Fetcher__AllowPrivateNetworks` is `false`
- Script running in the reader from a saved article (XSS)
- Bypassing authentication, anti-forgery protection or rate limits
