# Block 4 Rubric ↔ TSS2 Evaluator Crosswalk (Draft)

**Status:** Working draft for review; not an approved scoring contract  
**Scope:** CAPSTONE scenario evaluator definitions compared with `block4_capstone_tasks_scoring.md`  
**Inventory:** `block4_tss2_evaluated_item_inventory.csv`

This crosswalk compares rubric steps with the checks TSS2 currently defines. It does not assign rubric points to simulator conditions, change evaluator behavior, or claim a fresh in-game pass/fail run. The CSV records static evaluator requirements; its runtime-result column is intentionally marked “Not captured.”

## Draft mapping

| Rubric step | Rubric expectation | TSS2 evaluator coverage | Draft status / question |
|---|---|---|---|
| 1.1 (4) | Four first-floor rack devices (PDU1, AN-1, CN-1, IT2) in correct slots and named correctly | WP1 has exactly those four rack placement conditions. Patch Panel 1 is preplaced and is not a WP1 placement condition. | **Mapped by simulator; proposed customer rubric correction.** Recommend changing the rubric count from five devices to four. |
| 1.2 (3) | Two second-floor rack devices (PDU2, AN-2) in correct slots and named correctly | WP1 has exactly those two rack placement conditions. Patch Panel 2 is preplaced and is not a WP1 placement condition. | **Mapped by simulator; proposed customer rubric correction.** Recommend changing the rubric count from three devices to two. |
| 1.3 (3) | Six PCs/printers on correct desks and named correctly | WP1 has six desk PC/printer placement checks: IT1, Reception1/2, Data1/2/3. TestLaptop placement is now mapped to 4.1; AP-1 placement is also in the wireless section. | **Mapped.** The six PC/printer checks remain under 1.3. |
| 1.4 (5, critical) | Inter-switch physical link uses one crossover and one straight-through cable between the correct endpoints; failure is an automatic fail | WP1's crossover group checks the two player cables from AN-1 Fa0/1 and AN-2 Fa0/1 to their respective patch-panel Port 48 jacks. The scenario's preinstalled Port 48 permanent connection has two termination conditions. | **Mapped with stated critical rule.** The Port 48 termination conditions are mapped to 4.1 for rubric credit, as the student must terminate that path. Confirm the final rubric wording includes both patch-panel endpoints and the cable-type pairing. |
| 1.5 (5) | Four first-floor structured cabling punch-down and patch connections | WP1 evaluates required player cable runs and selected permanent terminations. | **Mapped in CSV;** the four connection set is identified by the current row-level associations. |
| 1.6 (5) | Six second-floor structured cabling punch-down and patch connections | Same WP1 cable-run and termination evaluators. | **Mapped in CSV;** the six connection set is identified by the current row-level associations. |
| 2.1 (5) | Hardening credentials/settings on AN-1 and AN-2 | WP2 checks expected hostnames, hardening values, management SVIs, and unused-port settings on both switches. | **Likely covered, with scope differences.** Confirm the customer's exact hardening checklist and whether management SVI and unused-port settings belong in this 5-point step. Verification-command and saved-configuration evidence are not part of the current evaluator result. |
| 2.2 (6) | Create and name all required VLANs on both switches | WP2 checks the required Management, Reception, Data, Native, and Dead VLAN names/state on both switches, and rejects unexpected non-default VLANs. | **Likely covered.** Confirm the rubric's required VLAN list and whether the strict extra-VLAN rejection is intended. |
| 2.3 (8, critical) | Trunk interfaces: AN-1 Fa0/1, AN-2 Fa0/1, and AN-1 Fa0/6, with the required native VLAN and allowed VLANs | WP2 checks those three interfaces as operational trunks with configured native VLAN and exact allowed VLAN set. | **Mapped; proposed customer rubric expansion.** Add AN-1 Fa0/6 to the rubric. Critical dependency/point withholding is not represented by the evaluator condition itself. |
| 2.4 (6) | AN-1 access ports 2, 3, 4, 5 in designated VLANs | WP2 checks AN-1 Fa0/2–Fa0/5 for operational access mode, designated VLAN, and PortFast. | **Directly covered with an extra PortFast requirement.** Confirm PortFast is included in the rubric's expected standard. |
| 2.5 (5) | AN-2 access ports 2, 3, 4 in designated VLANs | WP2 checks AN-2 Fa0/2–Fa0/4 for operational access mode, designated VLAN, and PortFast. | **Directly covered with an extra PortFast requirement.** Confirm PortFast is included in the rubric's expected standard. |
| 3.1 (4) | Hardening credentials/settings on CN-1 | WP3 checks CN-1 hostname and scenario-required hardening settings. | **Likely covered.** Confirm the exact rubric checklist and whether hostname is scored here. |
| 3.2 (10, critical) | Fa0/0.310, Fa0/0.120, Fa0/0.330 with correct encapsulation and addresses | WP3 checks parent Fa0/0 and all three configured VLAN subinterfaces for operational state, dot1q VLAN, address, and mask. Each subinterface loop emits a condition with the same ID `WP3.Subinterfaces`. | **Likely covered, pending value comparison.** Verify scenario VLAN/address values against the TO. The repeated condition ID should be normalized or explicitly represented before using these rows as separate SCORM interactions. Critical dependency/point withholding is not currently applied here. |
| 3.3 (6) | Physical Fa0/1 customer-side WAN address/mask per Circuit Letter | WP3 checks physical provider-facing Fa0/1 operational state and the scenario customer address with 255.255.255.252. | **Mapped, pending Circuit Letter comparison.** This is the physical WAN interface, not logical subinterface Fa0/1. |
| 3.4 (10, critical) | Static default route to `10.10.192.1` | WP3 checks a default route whose next hop matches the scenario's provider address. | **Likely covered, pending value comparison.** Confirm the CAPSTONE provider address is `10.10.192.1`; the evaluator is scenario-driven rather than hardcoded to that literal. Critical dependency/point withholding remains a scoring decision. |
| 4.1 (2) | Place WAP and TestLaptop in their intended locations; complete required Port 48 termination | WP1 maps AP-1 and TestLaptop placement, AP uplink paths, AN-1 Fa0/7 readiness, and Infrastructure013 Port 48 terminations to 4.1. | **Mapped per current decision.** Location target still needs to match the rubric's Guest Lounge ceiling wording. |
| 4.2 (8) | Configure AP local settings: management IP, SSID, WPA2-PSK passphrase, and channel | WP4 `APManagementAddress` checks the address entered in the Management Desktop's AP Browser against the scenario-derived expected address. `APConfig` checks SSID/passphrase/channel. | **Mapped in evaluator and inventory.** CAPSTONE now uses the rubric SSID `GUEST-883`. |
| 4.3 (5) | Disable WPS, change the default AP administrator password, and verify the laptop's DHCP address and RedWolf page | WP4 now has separate `APAdminPassword` and `APWpsDisabled` results. Existing conditions cover laptop association, DHCP lease, and RedWolf evidence. | **Mapped in evaluator and inventory.** CAPSTONE uses `abcd1234` as a temporary non-default password until the customer provides the Technical Order value. Replace it before customer release. |

## Cross-cutting scoring and reporting notes

- The rubric is 100 points, passes at 70, awards no partial credit unless stated, and marks 1.4, 2.3, 3.2, and 3.4 critical. Current WP condition results are pass/unmet checks; they do not implement those rubric points, threshold, immutable attempt snapshots, or critical-step dependency deductions.
- Several checks are deliberately broader or narrower than rubric rows. Do not assign point values by counting evaluator conditions. A rubric row may map to multiple simulator conditions, and a single aggregate simulator condition may span multiple rubric requirements.
- Current conditions are generated from scenario requirements. The exported rows describe the CAPSTONE definitions read from source, not a live student's attempt. Per-attempt status should be exported separately when an assessment snapshot exists.
- Before stable SCORM IDs are assigned, decide how to represent repeated `WP3.Subinterfaces` entries and aggregate `WP4.APConfig`. IDs need to identify the rubric result intended for LMS reporting, while detailed condition IDs can remain evidence in the external report.
- WP evaluation no longer includes switch/router diagnostic-command evidence, save evidence, or laptop `ipconfig`/provider diagnostics. The CLI and network features remain available for training, and the older condition rows have been removed from the current-inventory CSV.
- The CSV and CAPSTONE scenario currently use `abcd1234` only as a temporary AP password target. The customer Technical Order value remains pending.

## Recommended review order

1. Resolve the outstanding content values: 4.1 AP mounting location and 4.3 customer Technical Order password. The 4.2 SSID now matches the rubric (`GUEST-883`).
2. Confirm the equipment and connection lists behind 1.1–1.3 and 1.5–1.6, then map each simulator condition to a rubric row or mark it out of scope.
3. Compare all scenario-derived VLAN, subinterface, WAN, and provider-route values with the customer TO/Circuit Letter.
4. Approve the rubric-step mapping and critical dependency rule before defining SCORM interaction IDs or scoring snapshots.

## Sources checked

- `Docs/block4_capstone_tasks_scoring.md` — provided rubric.
- `Assets/Scripts/TssPhysicalWorkPackageEvaluator.cs` and `Assets/Scripts/TssPlacementEvaluator.cs` — WP1 checks.
- `Assets/Scripts/TssNetworkWorkPackageEvaluator.cs` — WP2–WP4 checks.
- `Assets/Scripts/TssNetworkSessionState.cs` — AP configuration acceptance checks.
- `Assets/StreamingAssets/Scenarios/capstone.json` — CAPSTONE requirements and values.
- Gmail messages “TSS2 Moodle / SCORM Integration: Summary and Action Plan” and “TSS2 Moodle SCORM Two-Attempt Prototype Test Plan” — downstream inventory and prototype context.
