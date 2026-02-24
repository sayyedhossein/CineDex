بسم الله الرحمن الرحیم

# CineDex CLI

CLI app to scrape IMDb movie data and generate markdown from `assets/templates/movie-template.md`.
Target framework: `.NET 10` (`net10.0`).

## Architecture

The solution is split into projects with strict dependencies:
- `CineDex.Core`: domain models and core contracts.
- `CineDex.Application`: use-cases and port interfaces.
- `CineDex.Infrastructure`: external adapters (IMDb scraping, file/json/template IO).
- `CineDex.Cli`: command-line parsing and composition root.

## Settings

The app reads `settings.json` from:
- explicit file path via `--settings`, or
- current working directory (`./settings.json`) when `--settings` is not provided.

Current `settings.json` shape:

```json
{
  "outputDirectory": "movies",
  "templatePath": "assets/templates/movie-template.md",
  "topMoviesTemplatePath": "assets/templates/top-movies-template.md",
  "xpathsPath": "config/scrapers/imdb-xpaths.json",
  "imdbAcceptLanguage": "en-US,en;q=0.9",
  "imdbUserAgent": "",
  "imdbCookieHeader": ""
}
```

Precedence:
- CLI option (`--output`, `--template`, `--top-template`, `--xpaths`)
- `settings.json`
- built-in defaults (`movies`, `assets/templates/movie-template.md`, `assets/templates/top-movies-template.md`, `config/scrapers/imdb-xpaths.json`)

## Build

```bash
dotnet build src/CineDex.Cli/CineDex.Cli.csproj
```

## Usage

Run the built executable directly:

Linux:

```bash
./CineDex.Cli add --imdb-id tt3921314
./CineDex.Cli add --title "Muhammad: The Messenger of God" --year 2015
./CineDex.Cli add --title "Muhammad: The Messenger of God" --year 2015 --settings ./settings.json
./CineDex.Cli top250
./CineDex.Cli top250 --settings ./settings.json
```

Windows:

```powershell
.\CineDex.Cli.exe add --imdb-id tt3921314
.\CineDex.Cli.exe add --title "Muhammad: The Messenger of God" --year 2015
.\CineDex.Cli.exe add --title "Muhammad: The Messenger of God" --year 2015 --settings .\settings.json
.\CineDex.Cli.exe top250
.\CineDex.Cli.exe top250 --settings .\settings.json
```

Developer/source run:

```bash
dotnet run --project src/CineDex.Cli -- add --imdb-id tt3921314
```

## Optional switches

- `--settings ./settings.json`
- `--seen [true|false]`
- `--owned [true|false]`
- `--wishlist [true|false]`
- `--vibe "text"`
- `--media-location "/path/or/url"`
- `--dates-seen "2025-11-11,2025-12-01"`
- `--rottentomatoes-page m/muhammad_the_messenger_of_god`
- `--tmdb-id movie/315859`
- `--wikipedia-entry Muhammad:_The_Messenger_of_God_(film)`
- `--letterboxd-page muhammad-the-messenger-of-god/`
- `--template assets/templates/movie-template.md`
- `--top-template assets/templates/top-movies-template.md`
- `--xpaths config/scrapers/imdb-xpaths.json`
- `--output ./movies`

Derived links:
- `Wikipedia Entry` link is built as `https://en.wikipedia.org/wiki/{wikipedia-entry}`
- `Letterboxd Page` link is built as `https://letterboxd.com/film/{letterboxd-page}`
- `RottenTomatoes Page` link is built as `https://www.rottentomatoes.com/{rottentomatoes-page}`

## Output naming

Generated markdown files follow:

`YEAR - TITLE.md`

Top 250 output file:

`IMDB Top 250 Movies.md`

If an output movie file already exists, the app will prompt:
- `Overwrite`
- `Keep both` (creates `... (2).md`, `... (3).md`, ...)
- `Cancel`

## IMDb session/cookies (optional, for basic users)

If IMDb blocks requests from your network, copy your browser request headers into `settings.json`.

### Step-by-step (Chrome / Edge / Brave / Firefox)

1. Open `https://www.imdb.com/title/tt3921314/` in your browser.
2. Press `F12` to open Developer Tools.
3. Open the `Network` tab.
4. Reload the page (`Ctrl+R`).
5. In Network list, click the main page request (Type is usually `document`).
6. Open the `Headers` section.
7. Find and copy these request headers exactly:
   - `User-Agent`
   - `Cookie`
   - `Accept-Language` (optional, usually `en-US,en;q=0.9`)
8. Paste them into `settings.json`:

```json
{
  "imdbAcceptLanguage": "en-US,en;q=0.9",
  "imdbUserAgent": "PASTE_USER_AGENT_HERE",
  "imdbCookieHeader": "PASTE_COOKIE_HERE"
}
```

9. Save `settings.json` and run the app again.

Security note:
- `imdbCookieHeader` is sensitive session data. Do not share it or commit it to git.
