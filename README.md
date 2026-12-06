# Bible bookmarks

A static website for the reading rotation in `BibleReaderApp`. Each visitor keeps their own bookmarks in the browser. There are no accounts and no server.

The site address is [https://biblebookmarks.app](https://biblebookmarks.app). `www.biblebookmarks.app` and the original Azure host `ambitious-field-0fe75c710.6.azurestaticapps.net` send the browser there before the app opens. Preview hosts such as `ambitious-field-0fe75c710-20.centralus.6.azurestaticapps.net` are not redirected. Bookmarks saved on an old address are carried in the link fragment (`/migrate#...`), which stays in the browser and is not sent to the server. If biblebookmarks.app already has its own bookmarks in that browser, it asks before replacing them. The next visit from the old address only redirects. Share links and sync links use the address currently open, so a preview link stays on that preview. The install manifest uses a relative start address for the same reason.

You read one chapter at a time. The chapter on screen is the current reading. **Next Reading** marks that chapter finished and moves to the next reading: the chapter where you left the next bookmark. With one bookmark, the next reading is the next chapter in that same range. At the end of a bookmark's books, it wraps to the first book in its range.

## Run it

Install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), then from this folder:

```bash
dotnet test BibleReader.Web.sln
dotnet run --project src/BibleReader.Web --launch-profile http
```

Open `http://localhost:5269`.

A new browser starts with one bookmark named Full Bible, covering Genesis through Revelation, at Genesis 1. The plan is stored in `localStorage` under `bible-reader.plan.v2`. Download a copy from **Bookmarks** if you want a backup. The BibleGateway link only opens when you choose it. A bookmark still named Genesis–Revelation that covers the whole Bible is renamed to Full Bible the next time this browser opens the plan. A name you chose is left as it is.

## What you can do

- **Today** shows the current reading, opens it with BibleGateway in the KJV print view (`interface=print`), and moves to the next reading. For about eight seconds, **Undo** puts the previous chapter back and syncs that restore. Upcoming passage links use that same address.
- A first visit shows a short welcome. **Got it** hides it on this device. **Help** can show it again. It waits until a share link or a sync join is finished.
- A brand-new plan can start as the whole Bible, as the Old Testament and the New Testament, or as those two plus Psalms and Proverbs. The Old Testament bookmark in that third plan skips Psalms and Proverbs. **Bookmarks** can start from a plan later, and it asks before replacing what is already there.
- **Upcoming** lists the next readings without saving that move. The console app's numeric argument did save.
- **Bookmarks** adds, renames, reorders, and deletes bookmarks, and sets the book range and the current chapter. Names are labels. A name can be "Morning psalms" or "Genesis-Leviticus"; the range is chosen separately.
- **Download a copy** writes the version 2 JSON file. **Import a JSON file** reads that file, or the original console file, back into this browser.
- **Share** copies a link to this site. The link lists bookmark names and book ranges, in rotation order. It does not include the current reading or any chapter. A skipped book, such as Psalms left out of the Old Testament, is included so the copy keeps that skip. On a phone, the same panel can open the share sheet. That is a one-time copy. **Sync** is different: devices that share a sync code stay on the same bookmarks, including the current reading.
- **Help** explains reading, bookmarks, the difference between a share link and a sync code, and how to add the site to a phone's home screen.

The site is an installable web app. The name is Bible bookmarks, the short name is Bookmarks, and the theme color is the dark green `#1f4d45`. The published service worker keeps a versioned cache of that build and deletes the previous cache when a new build activates. Page loads try the network first, so an open tab does not stay on an old build forever. Requests under `/api/` are not intercepted and are not cached. `staticwebapp.config.json` still sends unknown pages to `index.html` and leaves `/api/*` for the functions.

## Sync between devices

Sync does not use an account or a password. **Turn on sync** on the Bookmarks page creates a long random code in the browser, uploads the bookmarks already on this device, and shows the code as text, a QR code, and a link such as `https://example/sync#<code>`. Another device opens that link, scans the QR code, or uses **Join with a code**. The code is the only key. Anyone who has it can read and change that set. If the code is lost on every device, the synced set cannot be opened again. **Turn off sync on this device** forgets the code and keeps the bookmarks that are already here.

The app still keeps a copy in `localStorage`, so it works with no network. When sync is on, it pulls on load and when the tab becomes visible, and it pushes a moment after each change (Next Reading, edits, and so on). If both sides changed, the copy with the later `updatedAt` wins. A failure leaves the local bookmarks usable.

The API is an Azure Functions app in `api/`, deployed with the site (`api_location: api`). `GET /api/sync/{code}` returns the saved bookmarks and `updatedAt`, or 404. `PUT /api/sync/{code}` saves them and sets `updatedAt`. The code must be 20–128 URL-safe characters. The body must be a JSON object of at most 64 KB. The table key is the SHA-256 hash of the code, so the raw code is not stored as the key. The table is `SyncBookmarks` in storage account `stbiblereaderwelty`. The Functions app reads `SYNC_STORAGE_CONNECTION_STRING` from the Static Web Apps application settings. Do not put that connection string in the repo.

`staticwebapp.config.json` excludes `/api/*` from the single-page fallback so those calls reach the functions.

### Local API

Install [Azurite](https://learn.microsoft.com/azure/storage/common/storage-use-azurite) and the [Azure Functions Core Tools](https://learn.microsoft.com/azure/azure-functions/functions-run-local). Copy `api/local.settings.example.json` to `api/local.settings.json` (that file is gitignored) and leave `SYNC_STORAGE_CONNECTION_STRING` as `UseDevelopmentStorage=true`. Start Azurite, then:

```bash
cd api
func start
```

In Development the web app calls `http://localhost:7071`. The published site calls `/api` on its own host. `local.settings.json` allows the Blazor dev server at `http://localhost:5269`.

## Share a setup

The link looks like `https://example/#share=v1;Full%20Bible%7CGenesis%7CRevelation`. The text after `share=` is a short list: version `v1`, then each bookmark as `Name|Start book|End book`, separated by semicolons. A name that contains `\`, `|`, or `;` escapes those characters. The fragment stays in the browser, so Azure Static Web Apps does not need a new route. `staticwebapp.config.json` already sends `/`, `/upcoming`, and `/bookmarks` to `index.html`.

Opening the link shows the names and ranges and waits. **Use these bookmarks** starts every bookmark at chapter 1 of its first book and makes the first one the Current Reading. If this browser already has bookmarks, you can add the shared ones at the end instead. Replacing asks you to confirm. Nothing is stored until you choose, and the `#share=` part is then removed from the address bar. A damaged or unknown link shows a message and leaves the saved plan alone.

The original file looks like this (`samples/legacy-bookmarks.sample.json` is the excerpt used by the tests and by **Load the sample file**):

```json
{
  "CurrentName": "Revelation",
  "BookMarks": [
    { "Name": "Genesis-Leviticus", "Position": "Leviticus 15:1-33" },
    { "Name": "Psalm", "Position": "Psalms 22:1-31" }
  ]
}
```

On import, `Genesis-Leviticus` becomes a range from Genesis to Leviticus, and the position becomes the current book and chapter. `Psalm` is matched to Psalms. The label stays `Psalm`. Verse ranges in the old position are checked against the chapter list and then stored as a chapter, because every reading is one whole chapter.

The saved file stores the range and the chapter explicitly:

```json
{
  "version": 2,
  "currentBookmarkId": "…",
  "bookmarks": [
    {
      "id": "…",
      "name": "Psalm",
      "startBook": "Psalms",
      "endBook": "Psalms",
      "currentBook": "Psalms",
      "currentChapter": 22
    }
  ]
}
```

## Deploy to Azure Static Web Apps

Do not turn on authentication. This app has no API and no accounts.

```bash
dotnet publish src/BibleReader.Web/BibleReader.Web.csproj -c Release
```

Deploy the folder `src/BibleReader.Web/bin/Release/net8.0/publish/wwwroot`. It already contains `staticwebapp.config.json`, which sends unknown paths such as `/upcoming` to `index.html` and sets the file types Blazor WebAssembly needs.

A GitHub Action can publish first and then deploy that folder:

```yaml
- run: dotnet publish src/BibleReader.Web/BibleReader.Web.csproj -c Release -o published
- uses: Azure/static-web-apps-deploy@v1
  with:
    azure_static_web_apps_api_token: ${{ secrets.AZURE_STATIC_WEB_APPS_API_TOKEN }}
    action: upload
    app_location: published/wwwroot
    api_location: ""
    output_location: ""
    skip_app_build: true
```

Merging to master deploys the site with the Azure Static Web Apps workflow already in this repo. Leave authentication off.

## Where the old code stands

`BibleReaderApp` is the .NET Framework 4.8 console app. It is unchanged, apart from a comment pointing here, and still reads a bookmarks file from a path on the owner's machine. Build it on Windows with Visual Studio, as before. It is not what other people run.

The reading rules now live in `src/BibleReader.Core` (net8.0), with tests in `tests/BibleReader.Core.Tests`. The console app was not retargeted onto that library: it still compiles against the .NET Framework projects `BibleStudy`, `BibleModel`, and `ScriptureReferenceParser`. Those projects are the source the new library was ported from. The advance rule is the same one the console uses now: finish the current reading (including its verse range, such as `Revelation 4:1-11`), then show the next reading.

`BibleStudy.Web` is an older ASP.NET MVC site with user accounts. It is not used by this site.
