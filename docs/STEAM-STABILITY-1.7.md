# Steam stability 1.7.0-dev

The account, archive filter and Scout metric menus are owned by their controls. Closing an item no longer disposes the active menu inside WinForms' event dispatch. Commands are posted back to the owner, and queued commands become inert once the owner or popup is disposed. Switching accounts or closing the application cancels stale sign-in operations. A malformed server reply or outage keeps the saved DPAPI credential. An expired restore removes the credential only if it still matches the file that was read.

The UI distinguishes a local link from a verified Steam account. Without a configured HTTPS origin it exposes the local profile action in the header. A configured origin enables Valve's official sign-in artwork and the existing OpenID flow. After verification, the Steam account uses its public avatar if available and a shortened display name.

## Verification

The desktop suite exercised 120 offscreen menu lifecycle cycles across multiple routes, single deferred dispatch, a queued action after disposal, cancellation, outage, partial session data and a stale restore competing with a new credential. The server suite passed eight scenarios including a loopback HTTP flow with a controlled provider response, the health endpoint, provider verification, polling, nonce replay, expiry, session and logout. Neither suite uses an actual user's Steam session. [Valve authentication documentation](https://partner.steamgames.com/doc/features/auth) · [Steam Community OpenID guidance](https://steamcommunity.com/dev)

## Deployment

The Dockerfile and `steam-auth/render.yaml` are ready for a free validation service. A Render Free service provides an HTTPS origin with an ephemeral filesystem. A restart may invalidate pending transactions and prior sessions. For continuous service use one instance with a durable writable volume and HTTPS ingress, as described in the [existing deployment guide](STEAM-AUTH-1.6.md). [Render Free](https://render.com/docs/free) · [Render Blueprint reference](https://render.com/docs/blueprint-spec)

1. Use an account you control to deploy `steam-auth` from a branch authorized for deployment. Use the Docker runtime, `steam-auth/Dockerfile` and the configuration in `steam-auth/render.yaml`.
2. Set the server's `DEADLOCK_STEAM_AUTH_ORIGIN` to the assigned HTTPS origin and verify a successful response from `/health`.
3. Start the local build with the same environment variable. Confirm a Steam sign-in, restart the client, and verify sign-out with a real account.

A public HTTPS instance and a real Steam confirmation remain pending. The local setup has no configured project authentication origin or deployment credentials. No external service was created.
