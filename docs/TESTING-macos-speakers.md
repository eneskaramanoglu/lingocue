# macOS test: speaker separation (v1.4.0)

Standalone checklist for "Konuşmacıları ayır" with Whisper on Apple Silicon. The full checklist is
[TESTING-macos.md](TESTING-macos.md).

What the feature does: after Whisper recognizes the speech, a second model finds who spoke when (on the
CPU, while Whisper runs on the GPU). Lines are split where the speaker changes and get a K1, K2… badge;
lines where two people talk at once are marked for review.

## 1. Get a build

**Before the release (branch `feature/v1.4-diarization`):**

```bash
git clone https://github.com/eneskaramanoglu/lingocue.git && cd lingocue
git checkout feature/v1.4-diarization
brew install --cask dotnet-sdk          # once; needs .NET 10
brew install ffmpeg-full mpv            # once; plain "ffmpeg" has no libass
dotnet test --solution LingoCue.slnx    # all green
dotnet run --project src/LingoCue.App
```

**After the release:** install `LingoCue-1.4.0-osx-arm64.dmg` from the GitHub release, then run
`xattr -dr com.apple.quarantine /Applications/LingoCue.app`.

Logs: `~/Library/Logs/LingoCue/`. The line `Speakers: 4 in … turns, … overlaps` shows the result.

## 2. Test material

Best: one of your own table recordings. Otherwise make a four-voice clip with the macOS voices (Yelda,
Daniel, Samantha, Yuna; add missing ones in System Settings → Accessibility → Spoken Content → Voices):

```bash
mkdir -p ~/lingocue-speakers && cd ~/lingocue-speakers
say -v Yelda    -o 1.aiff "Bu arada biraz gariplik var, ben ne yemek isterdim biliyor musunuz?"
say -v Daniel   -o 2.aiff "I think we should order the soup first, it looked really good."
say -v Samantha -o 3.aiff "Almost, give me one more minute please."
say -v Yuna     -o 4.aiff "저도 그거 정말 좋아해요. 다음에 같이 가요."
say -v Yelda    -o 5.aiff "Ben o sırada çorba içebilirim, çok acıktım."
say -v Daniel   -o 6.aiff "This tastes like spinach and a little bit of onion."
say -v Samantha -o 7.aiff "I love the onion flavor in this dish, it is so good."
say -v Yuna     -o 8.aiff "양파 맛이 정말 좋네요."
for i in 1 2 3 4 5 6 7 8; do echo "file '$i.aiff'"; echo "file 'pause.wav'"; done > list.txt
ffmpeg -y -f lavfi -i anullsrc=r=22050:cl=mono -t 0.7 pause.wav
ffmpeg -y -f concat -safe 0 -i list.txt -ar 16000 -ac 1 speakers.wav
```

The order of speakers is Yelda, Daniel, Samantha, Yuna, then the same again.

## 3. Checklist

- [ ] **Dialog.** Transkribe → Whisper. Tick **Konuşmacıları ayır**: a **Kişi sayısı** box (2–8) and a short
  note appear. Choose 4 (for the synthetic clip: 4; for the mixed-language clip choose **Karışık** with
  Türkçe, İngilizce, Korece).
- [ ] **First run** downloads two small models (~36 MB) without a separate prompt; the status bar shows
  "Konuşmacılar ayrılıyor" near the end.
- [ ] **Result.** Lines carry K1–K4 badges. In the synthetic clip each sentence has one badge, and the same
  voice keeps the same badge throughout (Yelda's two lines share one, and so on).
- [ ] **Overlaps.** In a real recording, lines where people talk over each other have a **!**. The status bar
  counts them together with the doubtful lines.
- [ ] **Renaming.** Select a line → **Adlandır…** next to "Konuşmacı". Every speaker is listed with its line
  count. Rename K1 to a name and press **Uygula**: all of its lines change; **Geri al** (⌘Z) restores them
  in one step.
- [ ] **Names in subtitles.** Stil → Yazı → **Konuşmacı adını göster**. The preview shows "Name: …" only on
  lines where the speaker changes. Export SRT and check the same text is in the file.
- [ ] **Cache.** Run Transkribe again with the same settings: it offers the saved result. Change Kişi sayısı:
  it does not.
- [ ] **Speed.** For a 30-minute video, note how long it takes (Whisper alone vs. with speakers).
- [ ] **Gemini** still separates speakers itself; Kişi sayısı is not shown for it.

Report problems in issue #76 with the log lines starting `Speakers:` and `Whisper finished:`.
