# LingoCue user guide

*[Türkçe kılavuz](KULLANIM.md)*

LingoCue turns the speech in a video into text, corrects the text, translates it into other languages, and burns
the subtitles into the video in the style you choose or saves them as a separate file.

- [Installation](#installation)
- [First start](#first-start)
- [Step by step: from video to subtitles](#step-by-step-from-video-to-subtitles)
- [Editing subtitles](#editing-subtitles)
- [The top bar](#the-top-bar)
- [Search or command (Ctrl+K)](#search-or-command-ctrlk)
- [Style and background box](#style-and-background-box)
- [Exporting](#exporting)
- [AI engines and cost](#ai-engines-and-cost)
- [Preferences](#preferences)
- [Updates](#updates)
- [Troubleshooting](#troubleshooting)

On a Mac, press ⌘ wherever this guide says Ctrl.

## Installation

The downloads are on the [releases page](https://github.com/eneskaramanoglu/lingocue/releases/latest) on GitHub.

### Windows (64-bit)

1. Download `LingoCue-win-Setup.exe` and run it. It does not ask for admin rights; the app is installed in your user
   folder (`%LocalAppData%\LingoCue`), with shortcuts on the desktop and in the Start menu.
2. Windows may show "Windows protected your PC". This is expected, because the app is not signed with a paid
   code-signing certificate: **More info → Run anyway**.
3. To try the app without installing it, unpack `LingoCue-win-Portable.zip` and run `LingoCue.exe`
   (this version does not update itself; it tells you about new versions).

To uninstall: Windows **Settings → Apps → LingoCue → Uninstall**. Your preferences and the models you downloaded
(`%AppData%\LingoCue`) are kept. The `recovery` folder in it holds copies of work you have not saved, if there is any; they
never leave your computer and are not part of the diagnostics package.

### macOS 15 or newer (Apple Silicon: M1, M2, M3, M4)

1. Open `LingoCue-<version>-osx-arm64.dmg` and drag **LingoCue** to the **Applications** folder.
2. The app is not notarized by Apple. On the first start macOS may say that it is "damaged" or "can't be opened".
   Run this once in Terminal:

   ```sh
   xattr -dr com.apple.quarantine /Applications/LingoCue.app
   ```

3. After that, LingoCue opens like any other app.

### Nothing else to install

FFmpeg, which processes the audio and video, comes with the app. If you have an FFmpeg of your own, it is neither
touched nor used, so the result is the same on every computer. (Up to version 1.6, FFmpeg had to be installed separately.)

### The language of the app

The app starts in Turkish on a Turkish computer and in English on any other. You can change this under
**Settings → Preferences → General → App language**. The app then offers to restart, asks about unsaved work first, and
opens the same file again. This setting does not change the language of your subtitles.

## First start

The **Setup** list on the right of the welcome screen shows what is ready:

| Row | Meaning |
| --- | --- |
| FFmpeg | Opens and exports videos. It comes with the app and should say "ready". |
| Gemini key | For correction, translation and transcription in the cloud. Not needed with the local engines. |
| Whisper model | The local speech model. It is downloaded once, on the first transcription (~1 GB). |
| Hardware | Your graphics card and memory, and whether the preferences suit them. |
| Local model (Ollama) | A language model that runs on your computer (optional). |

**Recommended settings:** **Settings → Preferences → General → Use the recommended settings** chooses the Whisper model
and accuracy that suit your graphics card.

**Gemini key:** get a key from [Google AI Studio](https://aistudio.google.com/apikey) and paste it under
**Preferences → API keys**. It is kept in Windows Credential Manager or the macOS Keychain and is never written to
project files.

## Step by step: from video to subtitles

The three steps in the top bar show the order of the work: **Transcribe → Correct → Translate**.

1. **Open a video or an audio file.** Drag the file into the window, or use **Open video or audio** (Ctrl+O). The player
   and the timeline open on the left. Audio files (WAV, MP3, M4A, FLAC…) play over a black picture, and the subtitles
   are previewed there too. From an audio file you can export a subtitle file (SRT, VTT, ASS).
2. **Transcribe (Ctrl+T).** Turns the speech into text.
   - **Whisper (local):** free, and the video never leaves your computer. It uses the graphics card if there is one.
   - **Gemini Transcribe (cloud):** better with noisy videos and many speakers; about $0.005 per minute.
   - The result is the **Source** track. Lines the speech recognition was not sure about are marked with **!**; listen to
     them and check them.
   - In such a line, the uncertain words have an orange mark on the timeline. The word buttons under the edit box play
     from just before that word.
   - **Videos with several languages:** choose **Mixed (several languages)** as the spoken language and tick the
     languages spoken in the video (up to 3, e.g. Turkish, English and Korean). The language of each stretch of speech is
     detected among them and written in that language, and the lines get a label such as TR, EN or KO. A small language
     detection model (60 MB) is downloaded once, on first use. Changes of language within one sentence are not separated.
   - **Tell speakers apart:** tick this box for videos in which several people talk (e.g. a conversation at a table). With
     Whisper, choose the **Number of speakers** too; the right number makes the result clearly better. Who is speaking is
     worked out on your computer (~36 MB is downloaded on first use; about 2 minutes of extra work for a 30-minute video,
     at the same time as Whisper). Lines are split where the speaker changes and labeled **S1, S2…**. Lines in which
     two people talk at once are marked with **!**: there the speech recognition writes the louder voice and may miss the
     other. The guess is weak for very short utterances ("Yes", "Uh-huh"), so check those.
3. **Correct.** The AI fixes spelling, punctuation and proper names, and keeps the lines at a readable length. The result
   is a separate **Corrected** track; the original is kept. Lines that changed a lot are marked with **!**.
4. **Translate.** Choose one or more target languages (e.g. Spanish and Korean). Each language becomes its own track.
5. **Export (Ctrl+E).** Burn the subtitles into the video, or save them as an SRT, VTT or ASS file.

Tips:

- **Glossary:** add proper names (people, places, brands) to the project's glossary under **Subtitle → Glossary and
  context**. Both Whisper and the correction then write them as they are in the glossary. Locked terms are never changed.
- **Work that stops halfway:** if you cancel, the connection breaks or a quota runs out, the finished part is not lost, and
  you do not pay for it twice.
  - *Correction and translation:* the finished lines are in the new track. **Finish the remaining … lines** in the bar at the
    top, or **Subtitle → Retry failed lines**, sends only the rest. If you do not want the track at all, choose **Undo**.
  - *Transcription with Gemini:* long recordings are sent in parts of at most 25 minutes, and every finished part is kept in
    the project. **Finish the rest…** opens the Transcribe window; with **Go on where it stopped** checked, only the
    remaining audio is sent. Choose the same engine, model and language; other settings start from the beginning. Whisper
    runs on your computer for free and always starts from the beginning.
- **Save** (Ctrl+S) keeps the project as a `.lingocue` file. The video is not copied into the project; if you move it,
  LingoCue asks for it when you open the project.
- **If it closes before you save:** after a power cut or a crash, LingoCue asks about your unsaved work the next time it
  starts. **Recover** opens the work, **Later** keeps it for the next start, **Delete…** deletes the copy. Your own file does
  not change until you save, so remember to save after recovering.

## Editing subtitles

- Select a line in the **Lines** tab; edit its text, start and end in the box below.
- On the **timeline**, drag a block to move the line and drag its edges to make it longer or shorter. The waveform shows
  where the speech begins.
- **Split (Ctrl+B)** and **Merge (Ctrl+M)**, **Find and replace (Ctrl+F)**, **Undo (Ctrl+Z)**.
- The **Checks** tab lists problems with reading speed, line length and overlaps; click one to go to its line.
- In **mixed-language tracks**, each line shows a language label, and the box above the list shows only the lines in one
  language. The **Language** buttons under the edit box change the language of the selected line (Ctrl+Shift+L goes to the
  next one). Reading speed and uppercase follow the language of each line. Correction keeps every line in its own
  language; translation leaves lines that are already in the target language alone. When you export, **Split a
  mixed-language track into one file per language** writes one file for each language (e.g. `film.en.srt`).
- **Speakers:** the **Speaker** field in the edit box changes the speaker of the selected line. **Rename…** lists all
  speakers: write "Anna" instead of "Speaker 1", press **Apply**, and all of their lines change (undone in one
  step). With **Show the speaker's name** turned on in the **Style** tab, a line starts with the name when the speaker changes
  ("Anna: Enjoy your meal."); the preview, burned-in videos and SRT/VTT files all show it the same way.
- All shortcuts: **Help → Keyboard shortcuts**.

The reading rules (characters per line, characters per second) are under **Preferences → Subtitle rules**.
Korean automatically follows Netflix's rules (16 characters per line).

## The top bar

The menu, the steps of the work and the window buttons share one bar. Drag an empty part of it to move the window, and
double-click it to maximize. In a narrow window the menu moves under the **☰** button on the left. On a Mac the menu is in
the system menu bar at the top of the screen; Preferences and the update check are in the **LingoCue** menu.

## Search or command (Ctrl+K)

**Ctrl+K** (⌘K on a Mac), or **Search or command** in the top bar, searches everything from one box:

- **Commands:** type "translate", "export" or "dark" and press Enter.
- **Style settings:** type "size" or "outline"; the right tab opens, and the arrow keys change the value at once.
- **Subtitle lines:** type a word or two of the line; choosing it takes the video there.
- **Tracks and recent files:** type the name.

Accents and upper or lower case do not matter. Dimmed commands cannot be used at that moment.

When a job ends, a bar at the top says what came out of it and offers the next step as a button. The buttons only open the
right window or tab, except **Retry** and **Finish the remaining … lines**, which send those lines to the AI right away.

## Style and background box

The **Style** tab changes how the subtitles look. The preview updates at once and is identical to the exported video.

- **Tabs:** the settings are in six tabs: **Template**, **Text** (font, size, color, outline, shadow), **Box**,
  **Position**, **Effects** (fades, karaoke) and **Languages** (bilingual mode, subtitles by language).
- **Colors:** one click picks a common color; the box beside them offers every color. A ready-made color does not change
  the transparency.
- **Sliders:** every number has a slider, and the preview changes while you drag.
  - You can also drag the number itself left or right (**Shift** for fine steps). For an exact value, click the number and
    type it.
  - The slider covers the usual range; larger values can be typed.
  - Double-click a label to get the default value back. One drag is undone with one Ctrl+Z.
- **Moving it on the video:** while the Style tab is open, drag the subtitle on the video to move it, and drag the square at
  its corner to resize it.
  - It snaps to the center and the safe area; hold **Alt** to stop it from snapping.
  - The arrow keys move it in small steps, **Shift + arrow** in large ones.
  - The frame shows only while there is a subtitle on the screen. Lines with a position of their own (imported ASS) do not
    move.
- **Templates:** every template is a card.
  - The picture on the card shows the selected line on your video.
  - Click a card to apply it; Ctrl+Z undoes it. The card that matches the project's current look has a blue border.
  - **Save as template** makes your own style available in all projects.
- **Text:** font, size, bold and italic, letter spacing, UPPERCASE (by the rules of each line's language; in Turkish
  i → İ). You are warned about fonts that are not on the computer or lack Turkish or Korean letters; **Add a font file**
  copies a font to the project's `fonts` folder.
- **Background box:**
  - **Block box:** one rectangle behind all lines; the text keeps its outline.
  - **Line box:** a separate box behind each line.
  - **Full-width band:** a band from one side of the video to the other.
  - Box color, **opacity**, horizontal and vertical padding, border width and color.
  - **Corner radius** (block box): the rounded box is drawn from the text width measured in the font file. Lines that
    cannot be measured, or are long enough to wrap by themselves, get a square box.
- **Position:** nine alignments and the margins. The preview can show **safe area guides**.
- **Karaoke:** words change color as they are spoken (Shorts style). Works on tracks with word timings.
- **Bilingual mode:** shows a second track (e.g. a translation) below the main subtitle.
- **Subtitles by language:** for videos in several languages, choose what to show **Above** and **Below** for each spoken
  language: nothing, the original, or a translation. For example:

  | Spoken | Above | Below |
  |---|---|---|
  | English | Do not show | None |
  | Turkish | English translation | None |
  | Korean | English translation | Turkish translation |

  The lower line uses the second style of bilingual mode. If a translation the plan needs is missing, the card says so.
  **Translate what is missing** sends only those lines to the AI. The plan applies to the preview, burned-in videos, the
  subtitle overlay and files. In SRT the two lines are written one below the other in the same subtitle.

## Exporting

**Export** (Ctrl+E):

- **Burn into the video:** the subtitles become part of the picture and look the same in every player. It is much faster
  with a graphics card (NVIDIA, AMD, Intel or Apple) as the encoder.
- **Subtitles you can turn off (MKV/MP4):** the video is not re-encoded, and the viewer can turn the subtitles on and off.
  MKV keeps the styles, MP4 only the plain text.
- **Subtitle file:** SRT (the most common), WebVTT (web) or ASS (with style, karaoke and boxes).
- **Subtitle overlay (Premiere Pro / DaVinci Resolve):** a MOV with a transparent background that contains only the
  subtitles, with the video's size, frame rate and length. Details below.

When you burn subtitles in, you can choose the **Format**:

| Format | For | Note |
|---|---|---|
| H.264 · MP4 | Sharing (YouTube, social media) | 8-bit, plays everywhere |
| HEVC 10-bit · MP4 | High quality for 4K and 10-bit sources | Fast if the graphics card supports it, else slow on the processor (x265) |
| ProRes 422 HQ · MOV | A master copy for editing | ~2.6 GB per minute in 4K |

Burning in always encodes the picture once more. If you want no loss at all, use the subtitle overlay.

### Working with Premiere Pro (4K, long videos)

1. Export your video from Premiere (or work with the source file in LingoCue) and prepare the subtitles in LingoCue.
2. **Export → Subtitle overlay**, codec **QuickTime Animation**. For a 40-minute 4K video this takes about
   13–15 minutes, and the file is ~160 MB. If the style has a fade and the overlay includes it, the file grows about
   10 times (~1.7 GB). You can also add the fade in Premiere.
3. Import the MOV into Premiere and put it on track **V2** above the video, at 00:00.
4. Do the final export in Premiere. The picture is encoded only once, and 10-bit and HDR are kept.
5. If you correct the subtitles later, make only the overlay again and replace the file on V2.

If you prefer to work with an SRT in Premiere, export an SRT. Boxes, the bilingual layout and colors then have to be set
again in Premiere.

Exports run in the background; follow them under **Jobs** at the bottom right.

> Background boxes and the band are drawn with libass. Burned into the video they look the same everywhere; as a separate
> ASS file, players without libass may show them differently.

## AI engines and cost

| | For | Cost | Privacy |
| --- | --- | --- | --- |
| Whisper (local) | Transcription | Free | The video stays on your computer |
| Gemini Transcribe | Transcription | ~$0.005/min | The audio is sent to Google |
| Gemini (Flash/Pro) | Correction, translation | Usually under one cent for a short video | The text is sent to Google |
| Ollama (local) | Correction, translation | Free | The text stays on your computer |

- The estimated cost is shown before every run.
- With a **free Gemini key**, turn on **Preferences → Language model → Free tier**. Requests are then spaced out to
  stay under the limit, and do not time out. On the free tier Google may use the content you send to improve its products;
  use a paid key for confidential videos.
- **Local model (Ollama):** install it from [ollama.com](https://ollama.com) (Windows: `winget install Ollama.Ollama`,
  macOS: `brew install ollama`), download a model and choose it under **Preferences → Language model**.
  **Preferences → General → This computer** says which size fits your graphics card: about 4B with 4 GB, 8B with 8 GB,
  12B with 12 GB, and 20B or more with 16 GB and up.

## Preferences

**Preferences** (the gear button):

- **General:** the app's language, the transcription engine, the Whisper model, the spoken language, **Whisper accuracy**
  (Automatic / Best / Fast), spelling hints from the glossary, the update check.
  - *Best* (beam search) is more accurate but about two times slower; *Automatic* uses it when there is a graphics card.
  - The *large-v3 (full)* model is for graphics cards with 6 GB or more (3.1 GB download).
  - **Neural Engine acceleration** (Apple Silicon only): a part of Whisper runs on the Neural Engine. ~1.2 GB is
    downloaded on first use, and the first run can take a few minutes.
- **Language model:** the default engine (Gemini or Ollama), the models, the free tier, lines per request.
- **Subtitle rules:** line length, number of lines, durations, reading speed.
- **API keys:** the Gemini key.

## Updates

- LingoCue looks for a new version when it starts, at most once a day. GitHub is only asked for the number of the latest
  version; your videos, projects and keys are not sent. You can turn this off under **Preferences → General → Updates**.
- **Windows (installed with Setup.exe):** the update downloads in the background; press **Restart and update** in the bar
  at the top. If you have unsaved work, LingoCue asks first.
- **macOS and the portable zip:** the bar tells you about the new version; **Open the release page** takes you to the
  download, which you install over the old version.
- To check by hand: **Help → Check for updates**.

## Troubleshooting

| Problem | What to do |
| --- | --- |
| "FFmpeg was not found" | One of the app's files is missing (sometimes an antivirus program deletes it). Reinstall LingoCue; your settings and projects are not deleted. |
| "The recovery copy could not be written" | The disk may be full. Save your project and free some space; LingoCue tries again by itself. |
| Transcription is very slow | The status bar shows the device in use. If it says "CPU", choose the *large-v3-turbo* model. With NVIDIA cards, installing CUDA Toolkit 13 makes it faster. |
| "The model could not be loaded" | The graphics card may not have enough memory: choose a smaller model and update the driver. |
| Made-up text in silent parts | Such lines are marked with **!**; delete or correct them. |
| Gemini "429" or timeouts | Turn on **Free tier**; for the lines that were left out, use **Retry failed lines**; for a transcription that stopped, **Go on where it stopped**. |
| Cannot connect to Ollama | Make sure Ollama is running (`ollama serve`), then **Preferences → Language model → Connect and list**. |
| Korean letters show as boxes (□) | Choose the Korean font named in the warning in the Style tab, or add Noto Sans KR to the project. |
| macOS says the app is "damaged" | Run the `xattr` command from [Installation](#installation). |

**Reporting a bug:** **Help → Create a diagnostics package** saves a zip to the desktop (a summary, the latest logs and
the settings; the path of your home folder is hidden, and there are no keys in it). Then **Help → Report a bug (GitHub)**
opens a new issue: say what you did, and attach the zip. Logs: Windows `%AppData%\LingoCue\logs`,
macOS `~/Library/Logs/LingoCue`.
