# Quiz format `quiz/v1`

A practice quiz is **one JSON file** (UTF-8). Parents upload it in the parents' area, as a file or by pasting, or send it through the API. On upload, Lernkicker checks the file against the schema [`schema/quiz-v1.schema.json`](../schema/quiz-v1.schema.json) and the content rules below. A real test is [`quizzes/hsu/grain-and-elections.json`](../quizzes/hsu/grain-and-elections.json); [`quizzes/other/showcase-all-exercise-types.json`](../quizzes/other/showcase-all-exercise-types.json) uses every exercise type and every optional field once, to try them out or copy from.

The format's keys are English. The **content** (titles, questions, answers) is in whatever language the child learns in, usually German; declare it with `language`.

To have an AI assistant write one, give it the [prompt for AI assistants](ai-prompt/README.md); the upload page offers it for download (**Create with an AI**), with both schemas included.

Check locally:

```sh
pip install jsonschema
python3 tools/validate_quizzes.py my-quiz.json
```

## Structure

```json
{
  "$schema": "../../schema/quiz-v1.schema.json",
  "format": "quiz/v1",
  "id": "hsu-water-cycle",
  "title": "Der Wasserkreislauf",
  "subject": "science",
  "gradeLevel": 4,
  "language": "de",
  "topic": "Wasser",
  "durationMinutes": 20,
  "shuffle": true,
  "exercises": [ ... ]
}
```

| Field | Required | Meaning |
| --- | --- | --- |
| `format` | yes | always `"quiz/v1"` |
| `id` | yes | lower-case letters, digits and `-`, 3–64 characters. Uploading the same `id` again creates a new version; results stay with the old version. |
| `title` | yes | title the child sees |
| `subject` | yes | `science` (Bavarian HSU / Sachunterricht), `german`, `math`, `english`, `religion`, `ethics`, `music`, `art`, `sports`, `crafts`, `other`. The app shows the subject name in the user's language. |
| `gradeLevel` | no | school year, 1–13. Leave it out for material for adults (e.g. for work); the app then shows "for adults". |
| `language` | no | language of the content as a BCP 47 tag, default `"de"` |
| `topic` | no | e.g. "Wasser", for filtering |
| `description` | no | short text for parents |
| `durationMinutes` | no | estimated duration |
| `source` | no | e.g. "notebook entry of 20 Oct" |
| `shuffle` | no | default `true`: options, rows and statements are shuffled every round |
| `exercises` | yes | 1–50 exercises, in the order of the real test |
| `$schema` | no | path to the schema, so editors (VS Code, Rider) offer completion |

## Fields of every exercise

| Field | Required | Meaning |
| --- | --- | --- |
| `id` | yes | unique within the quiz |
| `type` | yes | `cloze`, `matching`, `ordering`, `trueFalse`, `freeText`, `multipleChoice`, `wordSearch`, `fallingWords`, `vocabulary`, `clock` |
| `instruction` | yes | the task as written in the test |
| `hint` | no | small usage hint below the instruction |
| `points` | no | maximum points of the exercise (see grading) |
| `explanation` | no | shown after grading, e.g. a mnemonic |
| `solutionText` | no | text for "show solutions"; without it the app builds one |
| `image` | no | a picture the whole exercise refers to, e.g. a map or a diagram (see [Pictures](#pictures)) |

## Exercise types

### `cloze`: fill in the gaps

Every `___` (three underscores) in `text` is a gap. `gaps[i]` belongs to the i-th gap and lists every spelling that counts as correct. With a `wordBank` the gaps become drop-downs, otherwise text inputs.

```json
{
  "id": "cycle", "type": "cloze",
  "instruction": "Setze ein.",
  "wordBank": ["verdunstet", "Wolken", "Niederschlag"],
  "text": "Die Sonne erwärmt das Wasser, es ___. Der Dampf bildet ___. Daraus fällt ___.",
  "gaps": [
    { "answers": ["verdunstet"] },
    { "answers": ["Wolken"] },
    { "answers": ["Niederschlag", "Regen"] }
  ]
}
```

### `matching`: match each row to an option

Every row gets one of the `options` via a drop-down. An option may fit several rows. `answer` must equal one option exactly.

```json
{
  "id": "flour", "type": "matching",
  "instruction": "Weißmehl oder Vollkornmehl?",
  "options": ["Weißmehl", "Vollkornmehl"],
  "rows": [
    { "text": "Nur der helle Mehlkörper wird gemahlen.", "answer": "Weißmehl" },
    { "text": "Das ganze Korn wird gemahlen.", "answer": "Vollkornmehl" }
  ]
}
```

Each row may have an `image`, e.g. a plant to name.

### `ordering`: put steps in order

List the `steps` in the **correct** order (2–12). The app shuffles them, and the child taps them in order. A step counts as correct when it is in its position.

```json
{ "id": "bread", "type": "ordering", "instruction": "Bringe in die richtige Reihenfolge.",
  "steps": ["Säen", "Ernten", "Mahlen", "Backen"] }
```

### `trueFalse`: judge statements

```json
{ "id": "tf", "type": "trueFalse", "instruction": "Richtig oder falsch?",
  "statements": [
    { "text": "Getreide wird im Frühling geerntet.", "isTrue": false, "explanation": "Geerntet wird im Sommer." }
  ] }
```

Each statement may have an `image`.

### `freeText`: type the answers

One text input per entry in `fields`. Case and surrounding whitespace are ignored; list other spellings (e.g. endings) as further `answers`. With `anyOrder: true` every correct answer may be in any field, but each counts only once, and so does a word typed twice. So "Nenne vier Getreidesorten" works with four fields that each list every kind.

```json
{ "id": "principles", "type": "freeText", "instruction": "Schreibe die 5 Wahlgrundsätze auf.",
  "anyOrder": true,
  "fields": [ { "answers": ["frei", "freie"] }, { "answers": ["geheim", "geheime"] } ] }
```

Each field may have a `label`, e.g. `"Hauptstadt von Bayern:"`.

### `multipleChoice`

`correct` is the index of the correct option (from 0), or a list of indices when several are correct. 2–6 options per question.

```json
{ "id": "democracy", "type": "multipleChoice", "instruction": "Kreuze an.",
  "questions": [
    { "text": "Wählen darf man ab …", "options": ["10 Jahren.", "18 Jahren."], "correct": 1 }
  ] }
```

Each question may have an `image`. An option is either a text or a **picture answer**: an object with an `image` and an optional `text` under it. Text and picture options can be mixed; the solution names a picture option by its `text`, or else by its `alt`.

```json
{ "text": "Welche Form ist ein Dreieck?",
  "options": [
    { "image": { "src": "shapes/circle.svg", "alt": "Ein Kreis" } },
    { "image": { "src": "shapes/triangle.svg", "alt": "Ein Dreieck" }, "text": "Dreieck" }
  ],
  "correct": 1 }
```

### `wordSearch`: find the words in a grid of letters

The app hides the `words` in a square grid and fills the rest with random letters. The grid is **new every round**, so practising again means searching again, not remembering positions. The child taps the first and then the last letter of a word (either order works); a found word gets a coloured marker drawn around it and is crossed off the list under the grid. Each word is a part.

```json
{ "id": "grains", "type": "wordSearch", "instruction": "Finde die fünf Getreidesorten.",
  "words": ["Weizen", "Roggen", "Gerste", "Hafer", "Mais"],
  "level": "medium" }
```

| Field | Required | Meaning |
| --- | --- | --- |
| `words` | yes | 1–15 words, 2–14 letters each. Letters only (umlauts and `ß` are fine), no spaces, hyphens or digits. Shown in upper case in the grid |
| `size` | no | rows and columns, 5–14. Without it the app picks 8 to 12, enough for the words; 12 still fits a phone. If the words do not fit, the grid grows |
| `level` | no | `easy` (default), `medium` or `hard`, see below |
| `diagonal` | no | words may also run diagonally; overrides the level |
| `backwards` | no | words may also run right to left and bottom to top; overrides the level |
| `overlap` | no | words may cross and share a letter; overrides the level |

| `level` | Directions | Words cross |
| --- | --- | --- |
| `easy` | left to right, top to bottom | no |
| `medium` | also diagonal (down and up to the right) | yes |
| `hard` | also backwards: every direction | yes |

For example `"level": "easy", "diagonal": true` gives diagonal words that never cross. The app spreads the words evenly over the directions it may use, so there are about as many horizontal as vertical (and diagonal) words.

The filler letters are the alphabet plus the words' own letters, so an umlaut in the grid does not give a word away. The word list is shuffled like the other parts (see `shuffle`).

### `fallingWords`: catch the falling words (game)

A game for sorting terms into categories, or matching terms with their descriptions. The `words` fall from the top one after the other; at the bottom the app shows the word's `answer` and a few other `options`. The child taps the option the word belongs to, and the word drops onto it. A word that hits the ground before the child picks one counts as wrong. After each word the app shows the right option, so the game still teaches. Every word caught makes the next one fall a little faster (down to about half the time). Each word is a part, graded like a `matching` row.

```json
{ "id": "grain-or-not", "type": "fallingWords", "instruction": "Ist das ein Getreide?",
  "options": ["Getreide", "kein Getreide"],
  "words": [
    { "text": "Weizen", "answer": "Getreide" },
    { "text": "Kartoffel", "answer": "kein Getreide", "explanation": "Die Kartoffel ist eine Knolle." }
  ] }
```

| Field | Required | Meaning |
| --- | --- | --- |
| `options` | yes | 2–12 categories or short descriptions, at most 60 characters. Up to four sit side by side on a phone, so keep them short |
| `words` | yes | 1–30 words, each with `text` (at most 40 characters) and its `answer`, which is exactly one of the `options`. Optional: `explanation` (shown in the result) and an `image` that falls with the word |
| `level` | no | `easy` (default), `medium` or `hard`, see below |

| `level` | Options shown per word | First word falls in |
| --- | --- | --- |
| `easy` | 2 | 10 s |
| `medium` | 3 | 8 s |
| `hard` | 4 | 6 s |

With fewer `options` than the level shows, all of them are shown. The words always fall in a new random order. The scenery follows the look of the child's profile (football, space or unicorn), which a parent sets on the child's page. Because the game shows right away whether a word was caught, the app sends the answers of this exercise to the child's device, unlike the other types.

### `vocabulary`: translate words, one way or both

A vocabulary test: one list of words in the language being learned (`word`) with their `translation`, asked as typed answers. With `direction: "both"` (the default) every word is asked twice, word → translation and translation → word, so the same list tests both ways. The questions always come in a new random order, so the two directions of a word are not next to each other. [`quizzes/other/dutch-animals-test.json`](../quizzes/other/dutch-animals-test.json) is an example (Dutch–German).

```json
{ "id": "animals", "type": "vocabulary", "instruction": "Übersetze. Schreibe den Artikel mit.",
  "wordLanguage": "nl", "direction": "both",
  "words": [
    { "word": "de hond", "translation": "der Hund" },
    { "word": "de kat", "translation": "die Katze", "translationAlternatives": ["der Kater"] }
  ] }
```

| Field | Required | Meaning |
| --- | --- | --- |
| `wordLanguage` | yes | BCP 47 tag of the words, e.g. `nl`, `en`, `fr`. The child's device reads the words aloud in this language (🔊) |
| `translationLanguage` | no | BCP 47 tag of the translations; default: the quiz's `language` |
| `direction` | no | `both` (default), `wordToTranslation` (the word is shown, the translation typed) or `translationToWord` |
| `words` | yes | 1–50 words, each with `word` and `translation` (at most 100 characters each). Optional: `wordAlternatives` and `translationAlternatives` (other answers that count, e.g. a synonym), and an `image` shown with the question |

Each question is a part. An answer counts when it is **spelled right**: extra spaces and a `.`, `!` or `?` at the end don't matter, and a capital first letter is fine where the word starts small (phones capitalize it), but small letters where the answer has capitals ("hund" for "Hund") are wrong, and so is a missing or wrong article. List an answer without the article as an alternative if it should count. The read-aloud button uses the voices built into the child's device (see [`vocabulary` in lessons](lesson-format.md#vocabulary-words-in-another-language)).

### `clock`: read and set the analog clock

Practice for the analog clock. With `"mode": "set"` (the default) the child sees a time ("Viertel vor vier (3:45)") and drags the hands of a clock to it: the short hand to the hour, the long hand to the minutes. Like on a real clock, the short hand moves along when the long one turns, so a full turn of the long hand moves it by one hour. Buttons under the clock (±1 hour, ± minutes) do the same for a keyboard. With `"mode": "read"` the clock shows a time and the child types it (`3:45`, `03:45`, `3.45` and `15:45` all count).

Without `times`, every round draws **new random times**, so the child can practise again and again with the same quiz.

```json
{ "id": "set-clock", "type": "clock", "instruction": "Stelle die Uhr.", "mode": "set", "count": 5, "minuteStep": 5 },
{ "id": "read-clock", "type": "clock", "instruction": "Wie spät ist es?", "mode": "read", "times": ["3:45", "7:30", "11:05"] }
```

| Field | Required | Meaning |
| --- | --- | --- |
| `mode` | no | `set` (default): drag the hands; `read`: type the time shown |
| `times` | no | 1–20 fixed times on the 12-hour clock, `"H:MM"` (e.g. `"3:45"`, `"12:05"`). Without them the app draws random times every round |
| `count` | no | how many random times, 1–20, default 5 |
| `minuteStep` | no | random times are multiples of it: `60` (full hours), `30` (and halves), `15` (quarters), `5` (default), `1` (any minute). The long hand snaps to 5 minutes when dragged, or to 1 when a time needs single minutes |
| `prompt` | no | `set` mode: how the time is written: `both` (default, "Viertel vor vier (3:45)"), `digital` ("3:45") or `words` ("Viertel vor vier"). Words exist for German and English and five-minute steps; otherwise the digits are shown |

Each time is a part; it is right when the clock shows the same time. Because the device draws the clocks, it knows the times, like the falling words game; it is practice, so that is fine. The answer sends each time asked back with the time set, and the server only accepts a time the exercise could have drawn.

## Pictures

[`quizzes/other/showcase-pictures.json`](../quizzes/other/showcase-pictures.json) uses a picture in every place the format allows: on an exercise, on a `matching` row, on a `trueFalse` statement, on a `multipleChoice` question and as picture answers. Its pictures are in the folder next to it.

Pictures are files uploaded **together with the JSON**: the JSON names each one in an `image` object, and the parent uploads the JSON with its pictures, either as a `.zip` or by picking all files at once. Without pictures, a file stays exactly as before.

```json
"image": { "src": "plants/rose.jpg", "alt": "Eine rote Rose", "caption": "Die Rose", "credit": "Wikimedia Commons, CC0" }
```

| Field | Required | Meaning |
| --- | --- | --- |
| `src` | yes | Path of the picture relative to the JSON file, e.g. `plants/rose.jpg`. No URLs, no leading `/`, no `..`; letters, digits, umlauts, `-`, `_`, `.`, spaces and `/` |
| `alt` | yes | What the picture shows, in the content language (at most 200 characters). Screen readers read it, and the app shows it when the picture is missing |
| `caption` | no | Text under the picture |
| `credit` | no | Source and licence, shown small under the picture. Fill it in for pictures from the internet (e.g. Wikimedia Commons) |

How the upload finds the files:

- **Zip:** exactly one quiz or lesson `.json` file (other `.json` files are [animations](#animations-lottie)); `src` is relative to its folder. Folders such as `__MACOSX` are ignored; paths with `..` are refused.
- **Several files picked at once:** the browser sends file names without folders, so `plants/rose.jpg` also matches a file named `rose.jpg` (as long as only one file has that name).
- **API:** `POST` the raw JSON as before, a zip with `Content-Type: application/zip`, or a `multipart/form-data` form with the files.

Rules:

- Formats: PNG, JPEG, GIF, WebP and SVG, recognised by the file's content, not its name, and Lottie animations (a `src` ending in `.json`, see below). An SVG is cleaned on upload: only drawing elements stay, and scripts, event handlers, embedded HTML and links to anything outside the file are removed.
- At most 2 MB per picture and 20 MB for all pictures of one file together; at most 100 files per upload. The parents' page shrinks large photos (longest side 1600 px) before uploading, which also removes their metadata such as the GPS position.
- A picture used several times is uploaded and stored once.
- Issues: `missingImage` (no file for a `src`), `imageType` (not one of the formats), `imageTooLarge`, `imagesTooLarge`.
- Downloading a file with pictures (`GET …/{id}/zip`) gives a zip in the same layout, ready to change and upload again.

### Animations (Lottie)

Where a picture fits, an **animation** fits too: a `src` ending in `.json` names a [Lottie](https://airbnb.io/lottie/) animation, uploaded with the other pictures. It plays in a loop where the picture would be (and stands still on its first frame when the device asks for reduced motion). Use it where movement is the point, e.g. how particles move in ice, water and steam, or how a puddle dries up; [`lessons/science/water-particles.json`](../lessons/science/water-particles.json) is an example.

```json
"image": { "src": "water/particles-solid.json", "alt": "Wasserteilchen dicht in Reihen, sie zittern nur", "caption": "Eis" }
```

- The app plays animations with the light Lottie player: shape layers (paths, ellipses, rectangles, fills, strokes, gradients), solids, nulls, precompositions and transforms. On upload, picture and sound assets, fonts, text layers and expressions are removed, so draw text into the lesson, not into the animation. A `.json` file that is not a Lottie animation is refused (`imageType`).
- In a zip, or several files picked at once, the quiz or lesson is the JSON file with a `format`; every other `.json` file is an animation.
- `alt` matters even more than for a picture: it is what a screen reader says, and what the child sees if the animation cannot be played.
- Draw your own with [`tools/lottie/lesson_animations.py`](../tools/lottie/lesson_animations.py) (helpers from `make_animations.py`), or export one from an editor such as Lottie Creator or After Effects with Bodymovin, without text and images. Same limits as pictures: at most 2 MB.

## Grading

- Every gap, row, step, statement, field, question and word (`wordSearch`, `fallingWords`, and each direction of a `vocabulary` word) is a **part**. Without `points`, every correct part gives 1 point.
- With `points`: points reached = round(correct parts ÷ all parts × `points`), rounding half away from zero. Example: 7 steps, `points: 4`, 5 correct → 2.86 → 3 points.
- `cloze`, `matching` and `freeText` answers ignore case; `vocabulary` answers do not (see above).
- For `multipleChoice` with several correct options, a question counts only when exactly the correct options are selected.
- The mark is only a rough guide on the German 1–6 scale: from 95 % → 1, 83 % → 2, 67 % → 3, 50 % → 4, 30 % → 5, below → 6.
- An adult learner (a profile marked as adult) gets no mark, only points and percent.

## Content rules (checked by the app and `tools/validate_quizzes.py`)

- The number of `___` in `text` equals the number of entries in `gaps`.
- With a `wordBank`: every gap has at least one answer from the word bank.
- `matching`: every `answer` is one of the `options`.
- `multipleChoice`: every index in `correct` points to an existing option.
- `fallingWords`: every word's `answer` is one of the `options`.
- `clock`: every entry in `times` is a time like `3:45` (hour 1–12, minutes 00–59).
- `wordSearch`: every word has only letters, is at most as long as `size` (or 14), and appears only once (ignoring case).
- Exercise `id`s are unique within the quiz.

## Notes for authors (and for Claude)

- Write the content in the child's language and at their level (for Calvin: German, 4th grade).
- Create the exercises in the order and with the points of the real test, so the practice feels like the test.
- Give wrong answers an `explanation` where possible; it shows right after grading.
- Use pictures where the real test has them (maps, diagrams, photos of plants), and always write an `alt` that names what matters for the task.
