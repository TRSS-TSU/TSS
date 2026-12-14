# TSS2 Moodle build and attempt guide

## Build the correction-workflow test package

1. Open `C:\Unity\TSS2` with the Unity version pinned in `ProjectSettings/ProjectVersion.txt`. Exit Play Mode and save any intended scene edits.
2. In **File → Build Profiles**, make **Web** the active build profile. In Player Settings for Web, select the `TssLmsResponsive` WebGL template. Confirm that `MainScene`, `TSS`, and `Results` are enabled in the build. `MainScene` should launch first.
3. Select **TSS → Build → Build Moodle Correction Workflow Test**. Wait for `Builds/CorrectionWorkflowTest/BuildStatus.txt` to report `SUCCEEDED`.
4. Upload `Builds/CorrectionWorkflowTest/TSS2_MOODLE_CORRECTIONS_TEST.zip` as a **SCORM package** without extracting it. This test build offers **Open CAPSTONE Test** at startup and includes the **Complete CAPSTONE (Test)** helper. Use it for instructor testing with synthetic data.
5. Use the configured **TSS2 Attempt Archive Database** in the development course. The test builder includes the same-origin Moodle archive adapter and its existing database and field mapping. On another Moodle site or course, verify the archive host, database activity, field mapping, and learner access before packaging for that destination.

The ordinary **Build WebGL and SCORM 1.2** command uses the project's archive configuration. With the stock disabled configuration it runs the existing single-submission flow. An archive-enabled release needs a verified archive configuration and a build without the CAPSTONE completion helper.

## Moodle activity settings

- Add the package as a separate activity under **TSS Unity Game** for validation. Hide the instructor test activity from students.
- Set **Appearance → Display package → New window** for the separate-window checkpoint test. This lets you close the SCORM player and relaunch it from the activity page.
- Set **Force new attempt** and **Force completed** to **No**. A learner returning from a break re-enters the same activity and attempt. Use a new Moodle attempt for a new graded run.
- Use an activity grade configuration that displays the first SCORM score out of 100. For progression, verify a completion rule based on SCORM pass status. A gradebook restriction requiring 70 points would keep a 64-point official grade locked even after a passing correction. Verify how your Moodle configuration handles the SCORM mastery-score override.
- Confirm the test learner can launch in **Normal** mode and can add and read back their own entries in the archive. Preview and review launches are read-only.

## What attempts, sessions, checkpoints, and results mean

| Term | What TSS2 does |
| --- | --- |
| Moodle attempt | One SCORM attempt holds the official grade and progression status. It can span several browser launches. |
| TSS2 session | One scenario run with a stable ID. A resume restores that ID. Restart opens `MainScene`. A new graded run starts under a fresh Moodle attempt. |
| Gameplay checkpoint | Versioned JSON in the browser's IndexedDB. Moodle suspend data holds a compact reference and the submission stage. Resume requires the same Moodle activity, learner, attempt, and browser profile. |
| Initial submission | Sets the official Moodle score, records an immutable initial archive snapshot, and reveals rubric feedback. |
| Correction review | Shows a fresh rubric preview over the loaded training scene. The student can return to gameplay, compare the original rubric, or take a break. |
| Final submission | Records an immutable correction snapshot and updates progression. The gradebook keeps the initial score. |

The student earns progression when either recorded submission reaches 70% before display rounding and passes every critical task. Both conditions must hold on the same submission. For example, a 64-point initial grade and a qualifying 70-point correction leave 64 in the gradebook and unlock progression.

TSS2 autosaves after committed equipment placement, cable termination changes, and applied device configuration changes. **Save & Exit** confirms the browser transaction and Moodle suspend commit before telling the student it is safe to close. When a matching checkpoint exists, TSS2 opens the scenario selection with **Resume Attempt** at startup. Resume restores incorrect work, network state, running and startup configurations, and rubric evidence. There is no file download step.

The archive receives one record for each submission stage under the shared TSS2 session ID. A retry uses the same frozen report and stage identity. After Moodle and the archive confirm the final submission, TSS2 disables resume, removes the checkpoint reference, and deletes the local gameplay JSON and retry data. The archived initial and final records remain available to instructors.

## Acceptance checks

1. Launch CAPSTONE in Moodle's normal mode. Make a visible change and use **Save & Exit**. Wait for **Saved. You can close this window.**
2. Close the game window, then reopen the same Moodle activity in the same browser profile. Choose **Resume Attempt**. Verify the same equipment, cabling, or configuration is present. Repeat after an automatic checkpoint to verify recovery without the manual save.
3. Submit the initial result. Confirm its score in the SCORM report and find the initial stage in **TSS2 Attempt Archive Database**. Resume after another break and verify that the official grade and original rubric are available.
4. Submit the correction. Verify the final archive entry has the same session ID and a different submission stage. Verify the initial Moodle score is preserved and a qualifying correction changes progression to passed.
5. Relaunch the completed activity. Verify that **Resume Attempt** is unavailable. In the browser's development tools, confirm the completed session was removed from the `TssCorrectionSessions` IndexedDB database.

For development, run the focused Unity Play Mode test `TssCorrectionWorkflowTests` and `node --test Tools/Tests/corrections.test.cjs Tools/Tests/scorm.test.cjs`. The mock tests cover the transport, grade preservation, archive retries, and browser-data cleanup. Use the Moodle checks above to validate the deployed activity and its gradebook rules.

## Moodle pilot verification

The hidden [TSS2 Checkpoint and Corrections Test](https://moodle.foundry.prod.texnet1.net/mod/scorm/view.php?id=32617) was verified on December 11, 2026. The test closed and reopened the SCORM player after a manual save and again after an autosave during corrections. The resumed attempt restored all four CAPSTONE work packages and the original rubric. The final correction earned 100/100 with zero critical failures. Moodle recorded **Passed** and retained the initial score of **0/100** on attempt 1. The [Attempt Archive Database](https://moodle.foundry.prod.texnet1.net/mod/data/view.php?id=31840) contained the two records under session `E621280E`. Restart and a fresh SCORM launch both kept the completed run closed to resume.

The Moodle player warned that its server serves the WebAssembly file with a content type other than `application/wasm`. The pilot loaded using Unity's fallback. Use a landscape window for reading Results comfortably, since the narrow pilot popup clipped the sides of the rubric panel.
