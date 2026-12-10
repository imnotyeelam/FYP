# AGENTS.md (Codex)

Unity 6000.0.44f1 / URP 17.0.4 FYP game "The Broken Portal". Branch `fyp2-claude-development`.

Read before changing anything:
- `CLAUDE.md`: architecture, file locations, conventions, required gameplay invariants, safety and validation rules. They apply to every agent, not only Claude.
- `FYP_HANDOVER.md`: audited history; sections 60-68 describe the current story, ending, Magic Tutor, Main Menu, participant access and administration, the Ruin I bridge answer policy the Ruin III feedback layout, and the jump landing, book/tutorial button and Ruin II feedback polish; the end of section 63 lists the remaining release tests.

Current state: gameplay feature freeze. Build scenes: 0 `Assets/Scenes/MainMenu.unity`, 1 `Assets/Scenes/CozyWoodland_Production.unity`. Next phase: **Audio Design**, then standalone build/playtest. Do not add gameplay, survey, analytics, Settings or Credits unless the owner asks.

Hard rules (summary; details in CLAUDE.md):
- Do not commit or push without the owner's approval.
- Do not modify `MagicWorld_Development.unity` (reference), upgrade packages, regenerate GUIDs or mass-reformat.
- Storyline/audio must never grant, gate or change progression.
- AI backend lives in `E:\AIBackend` (deployed on Render). Never read or print `.env` values or participant codes; never send live `/feedback` requests (paid) without approval; never reset server-side quotas.
- Participant codes stay in memory only (`AIParticipantAccess`); never persist or log them.
- Verify in Unity (compile, Console, targeted Play Mode check) and update `FYP_HANDOVER.md` instead of creating new documents.
