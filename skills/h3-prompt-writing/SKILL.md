---
name: h3-prompt-writing
description: Write MiniMax H3 video generation prompts for T2VA, I2VA, FL2VA, L2VA, and Ref2VA. Use when rewriting multimodal requests into H3 prompt structures, composing integrated_multimodal_description, overall_soundscape, and non_diegetic_music, aligning keyframes, or defining reference labels for images, videos, and audio.
compatibility: Portable to any agent that can read local files — no external API calls, MiniMax Hub tools, or proprietary runtime required. The agents/openai.yaml file only adds optional ChatGPT/Codex UI metadata; it does not restrict the skill to OpenAI agents.
---

# H3 Prompt Writing

## Workflow

1. Identify the input mode: T2VA, I2VA, FL2VA, L2VA, or full-reference Ref2VA.
2. For base text/keyframe modes, read `references/base-en.txt` and follow its final prompt structure.
3. For full-reference mode, read `references/ref-en.txt` and follow its six-section rewrite format.
4. Preserve the exact field names, section order, labels, and timing notation from the selected guide.

## Base Modes

- T2VA: build the full audiovisual timeline from text.
- I2VA: start from the first frame and develop forward from it.
- FL2VA: describe the continuous path between the first and last frames.
- L2VA: infer a plausible opening and converge to the supplied last frame.

Use `integrated_multimodal_description`, `overall_soundscape`, and `non_diegetic_music` in the order shown in `references/base-en.txt`.

## Full-Reference Mode

Ref2VA rewrites use `subject_definitions`, `summary`, `retention_analysis`, `detailed_description`, `overall_soundscape`, and `non_diegetic_music` in that order. Reference labels stay consistent across all sections.

Read `references/ref-en.txt` for label rules, retention analysis, and complete examples.

## Output Rules

- Write rewrite sections in English; preserve dialogue, lyrics, and visible scene text in their original language.
- Describe each shot by composition, subjects, environment, actions, camera, sound, and the exact point where referenced content appears.
- Avoid plot summaries, unresolved reference labels, and timing that does not match the requested duration.
## Tips for Better Results
- Always match the total duration of the description to the requested video length (4–15 seconds).
- Keep reference labels consistent (e.g. `<Picture 1>`, `<Video 1>`, `<Audio 1>`) across every section.
- Prefer concrete visual and audio details over abstract words like "cinematic" or "beautiful".
- When using keyframes (I2VA / FL2VA / L2VA), clearly state how the first and/or last frame connects to the timeline.

## Local ComfyUI 0.46.0 Execution Alignment
- **Positive-only constraints**: Local H3 workflows use `BasicGuider` with no negative prompt / CFG slot. Convert every "avoid/no" requirement into positive visual, motion, and framing descriptions inside the prompt.
- **Exact tag mapping**: Local `MiniMaxH3ReferenceToVideo` / Director nodes strictly require `<Picture N>`, `<Video N>`, `<Audio N>` matching the connected input slots (never use `@图片N` directly in ComfyUI; map `@图片N -> <Picture N>`).
- **Strict first-frame lock vs. Ref2V**: Use `W11` (`MiniMaxH3ImageToVideo`, `first_frame` only) when the opening frame must match the storyboard keyframe pixel-for-pixel; `W27` / `W23` (`MiniMaxH3ReferenceToVideo`) treat images as references and may recompose.
- **Grid constraints**: Width and height must be multiples of 32 (e.g., `1280x736`, `1344x768`, `736x1280`), fps is fixed at `24`, and frame count follows `17k + 5` (`124` ≈ 5s, `243` ≈ 10s, `362` ≈ 15s).
- **Audio awareness**: H3 generates native stereo audio jointly with video. Explicitly specify dialogue (original language + speaker + lip-sync), ambient foley, or silence/minimal ambience if external voiceover (`Kitta Audio`) will replace the track in post.
