# AGENTS.md (Codex)

Unity 6000.0.44f1 / URP 17.0.4 FYP game "The Broken Portal". Branch `fyp2-claude-development`.

Read before changing anything:
- `CLAUDE.md`: architecture, file locations, conventions, required gameplay invariants, safety and validation rules. They apply to every agent, not only Claude.
- `FYP_HANDOVER.md`: audited history; sections 60-73 describe the current story, ending, Magic Tutor, Main Menu, participant access and administration, the Ruin I bridge answer policy the Ruin III feedback layout, and the jump landing, book/tutorial button and Ruin II feedback polish, and Audio Phases 1-3 (BGM, SFX, ambience, listening polish; sections 69-71) and Phase 4A learning-experience refinement (section 72) and Phase 4B presentation polish (section 73); the end of section 63 lists the remaining release tests.

Current state: gameplay feature freeze. Build scenes: 0 `Assets/Scenes/MainMenu.unity`, 1 `Assets/Scenes/CozyWoodland_Production.unity`. Next phase: **Audio Design**, now continued by Claude (owner decision, 11 Dec 2026; Phase 1 BGM and Phase 2 SFX/ambience done, `FYP_HANDOVER.md` sections 69-70, awaiting the owner's listening review), then standalone build/playtest. Codex should not start audio work unless the owner reassigns it. Do not add gameplay, survey, analytics, Settings or Credits unless the owner asks.

Hard rules (summary; details in CLAUDE.md):
- Do not commit or push without the owner's approval.
- Do not modify `MagicWorld_Development.unity` (reference), upgrade packages, regenerate GUIDs or mass-reformat.
- Storyline/audio must never grant, gate or change progression.
- AI backend lives in `E:\AIBackend` (deployed on Render). Never read or print `.env` values or participant codes; never send live `/feedback` requests (paid) without approval; never reset server-side quotas.
- Participant codes stay in memory only (`AIParticipantAccess`); never persist or log them.
- Verify in Unity (compile, Console, targeted Play Mode check) and update `FYP_HANDOVER.md` instead of creating new documents.
