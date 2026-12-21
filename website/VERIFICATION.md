# Getting Netbeast verified by Google (YouTube streamer mode)

Until Google verifies Netbeast, only accounts added as test users can connect YouTube, and they must reconnect every 7 days. Verification removes both limits. Google reviews sensitive permissions in about 10 days, sometimes longer, and may email follow-up questions, so watch the project owner's inbox.

## 1. Put the website online (free, GitHub Pages)

Google needs a public home page and privacy policy on a site you can prove you own.

1. On GitHub (signed in as **netbeastgaming**), create a new public repository named exactly **netbeastgaming.github.io**.
2. Upload `index.html`, `privacy.html` and `style.css` from this folder.
3. Repository **Settings → Pages**: Source **Deploy from a branch**, branch **main**, folder **/ (root)**. Save.
4. After a minute, check that https://netbeastgaming.github.io/ and https://netbeastgaming.github.io/privacy.html open.

## 2. Prove you own the site (Google Search Console)

1. Open https://search.google.com/search-console with the **same Google account that owns the Cloud project**.
2. Add property → **URL prefix** → `https://netbeastgaming.github.io/`.
3. Choose **HTML tag**, copy the `<meta name="google-site-verification" ...>` tag.
4. Paste it into `index.html` on the line marked for it (near the top), commit, wait a minute, then click **Verify**.

## 3. Fill in the app's branding (Google Cloud Console)

Google Cloud Console → your Netbeast project → **Google Auth Platform → Branding**:

| Field | Value |
|---|---|
| App name | Netbeast |
| User support email | your email |
| App logo | leave empty (a logo adds an extra review) |
| Application home page | https://netbeastgaming.github.io/ |
| Application privacy policy link | https://netbeastgaming.github.io/privacy.html |
| Authorized domains | netbeastgaming.github.io |
| Developer contact email | your email |

Save. Branding can't be changed while a review is running.

## 4. Use a "Desktop app" client (needed for the demo video)

Google asks for the demo video to show the browser address bar with the client ID in it. The google.com/device code page doesn't show it, so make a second client in the same project:

1. **Google Auth Platform → Clients → Create client → Application type: Desktop app**, name it "Netbeast".
2. Send the new **Client ID** and **Client secret** to be built into Netbeast. Netbeast then signs in through the browser (accounts.google.com, with the client ID in the address bar).

## 5. Declare the permission

**Google Auth Platform → Data Access → Add or remove scopes**: add `https://www.googleapis.com/auth/youtube` ("Manage your YouTube account"). Remove any others. Save.

When asked why, paste this:

> Netbeast is a Windows game launcher with a "streamer mode". When the user starts a game, Netbeast changes the category (and, only if the user turns it on, the title) of the user's current or next scheduled YouTube live broadcast to match, and switches it back when the game closes. To do this it calls liveBroadcasts.list (to find the user's active or upcoming broadcast), videos.list (to read the broadcast's current category), videos.update (to set the category) and liveBroadcasts.update (to set the title, optional). It also calls channels.list (mine=true) once a day to show the connected channel's name in Settings.
>
> A narrower scope isn't enough: youtube.readonly cannot update broadcasts or videos, and videos.update / liveBroadcasts.update require either youtube or youtube.force-ssl, which grant the same access. Netbeast requests youtube rather than youtube.force-ssl because it is the scope allowed for installed and limited-input apps. No other YouTube data is read or changed, nothing is uploaded or deleted, and tokens are stored only on the user's PC (encrypted with Windows DPAPI); there is no server.

## 6. Record the demo video

Record in English, upload to YouTube as **Unlisted**, and paste the link in the verification form. Keep it short (2–4 minutes). Show:

1. **Netbeast's home page** in the browser (https://netbeastgaming.github.io/), scroll to "How Netbeast uses YouTube".
2. **Open Netbeast → Settings → Streaming.** Show that YouTube is not connected.
3. **Click Connect… next to YouTube.** Point out the line "By connecting, you agree to the YouTube Terms of Service" with its links.
4. **The browser opens Google's sign-in.** Pause on the address bar so the `client_id=` part is readable. Sign in.
5. **Google's consent screen:** show that it says **Netbeast** and lists "Manage your YouTube account". Click Allow/Continue.
6. **Back in Netbeast**, show YouTube now says "✔ <your channel name>" — this is the channels.list use.
7. **Show the permission in action:** in YouTube Studio, open a scheduled or live stream and show its category (e.g. People & Blogs). In Netbeast, start a game. Return to YouTube Studio and refresh: the category is now **Gaming**. Close the game, refresh again: it's back.
8. *(Optional)* Turn on "Also change the stream title", start a game, and show the title change.
9. **Disconnect:** click Disconnect next to YouTube, then open https://myaccount.google.com/connections and show Netbeast is gone.

Tip: you can schedule a private test stream in YouTube Studio for the video, so you don't have to go live.

## 7. Publish and submit

1. **Google Auth Platform → Audience → Publish app** (status becomes "In production").
2. **Verification Center**: click **Prepare for verification / Submit**, check the details, add the demo video link and the justification, and submit.
3. Answer Google's emails promptly. If they ask for changes, send them along and Netbeast will be updated.

## YouTube quota (do this after approval)

Every YouTube project gets 10,000 quota units per day, **shared by all Netbeast users**. Each category change costs about 52 units (Netbeast skips the change when the category is already right, which costs only about 2). That's roughly 190 changes a day across everyone. If Netbeast gets popular, request more from the YouTube API Services quota form: https://support.google.com/youtube/contact/yt_api_form (YouTube may run a compliance audit first; Netbeast already shows the required YouTube Terms link, privacy policy and revoke link).
