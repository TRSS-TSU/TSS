# Block 4 Capstone — Tasks and Scoring Summary

## Assessment Overview

- **Total possible score:** 100 points
- **Passing score:** 70/100
- **Scoring rule:** Award points for each successfully completed performance step. Partial credit is not authorized unless specifically stated.
- **Dependency rule:** Failure on a critical step may prevent points on later dependent steps.
- **Critical steps:** 1.4, 2.3, 3.2, and 3.4.

## Scoring by Section

| Part | Area | Points |
|---|---|---:|
| 1 | Physical Layer Implementation | 25 |
| 2 | Data Link Layer Configuration | 30 |
| 3 | Network Layer Configuration | 30 |
| 4 | Application & Wireless Configuration | 15 |
| **Total** |  | **100** |

---

## Part 1 — Physical Layer Implementation (25 Points)

Purpose: Assesses the foundational physical setup. Errors may have cascading effects.

| Step | Task | Points | Scoring/verification notes |
|---|---|---:|---|
| 1.1 | Rack all 1st Floor equipment per the TO. | 4 | All five devices are in the correct slots and named correctly. |
| 1.2 | Rack all 2nd Floor equipment per the TO. | 3 | All three devices are in the correct slots and named correctly. |
| 1.3 | Place all end-user devices. | 3 | All six devices (PCs/printers) are on the correct desks and named correctly. |
| 1.4 **(Critical)** | Establish the inter-switch trunk link using the correct cable type (crossover). | 5 | Failure prevents Layer 2/Layer 3 communication between floors. |
| 1.5 | Cable all 1st Floor structured cabling (punch-down and patching). | 5 | All four structural/patch connections are correct. |
| 1.6 | Cable all 2nd Floor structured cabling (punch-down and patching). | 5 | All six structural/patch connections are correct. |
| **Subtotal** |  | **25** | |

## Part 2 — Data Link Layer Configuration (30 Points)

Purpose: Assesses switch configuration for logical separation and security.

| Step | Task | Points | Scoring/verification notes |
|---|---|---:|---|
| 2.1 | Apply all required device-hardening credentials to both switches (AN-1 and AN-2) per the TO. | 5 | Includes console, VTY, and enable passwords; user; banner; and related required settings. |
| 2.2 | Create and name all required VLANs on both switches. | 6 | Missing VLANs on either switch will break trunking. |
| 2.3 **(Critical)** | Configure trunk ports (Fa0/1) on both switches with the correct native VLAN. | 8 | The network fails without correct trunking. |
| 2.4 | Assign all access ports on AN-1 to their designated VLANs. | 6 | Ports 2, 3, 4, and 5. |
| 2.5 | Assign all access ports on AN-2 to their designated VLANs. | 5 | Ports 2, 3, and 4. |
| **Subtotal** |  | **30** | |

## Part 3 — Network Layer Configuration (30 Points)

Purpose: Assesses inter-VLAN routing and connection to the external network.

| Step | Task | Points | Scoring/verification notes |
|---|---|---:|---|
| 3.1 | Apply all required device-hardening credentials to the Core Router (CN-1). | 4 | Includes passwords, banner, and related required settings. |
| 3.2 **(Critical)** | Configure all router subinterfaces with correct encapsulation and IP addresses. | 10 | Fa0/0.310, Fa0/0.120, and Fa0/0.330; enables all inter-VLAN routing. |
| 3.3 | Configure the physical WAN interface (Fa0/1) with the correct customer-side IP address. | 6 | IP address and subnet mask must match the Circuit Letter. |
| 3.4 **(Critical)** | Configure the static default route to the provider side. | 10 | `ip route 0.0.0.0 0.0.0.0 10.10.192.1`; enables NIPRNet access. |
| **Subtotal** |  | **30** | |

## Part 4 — Application & Wireless Configuration (15 Points)

Purpose: Assesses end-user service configuration and secure wireless access.

| Step | Task | Points | Scoring/verification notes |
|---|---|---:|---|
| 4.1 | Place the wireless access point (WAP) in the correct location. | 2 | Guest Lounge ceiling. |
| 4.2 | Configure the WAP with the specified SSID, WPA2-PSK passphrase, and channel. | 8 | SSID: `GUEST-883`; passphrase: `Lounge16!wpa`; channel: `11`. |
| 4.3 | Disable WPS and change the WAP default administrator password. | 5 | Complete per TO instructions. |
| **Subtotal** |  | **15** | |

## Instructor Scoring Checklist

Use the following fields when grading:

| Part | Maximum | Points Earned |
|---|---:|---:|
| Part 1 — Physical Layer Implementation | 25 | |
| Part 2 — Data Link Layer Configuration | 30 | |
| Part 3 — Network Layer Configuration | 30 | |
| Part 4 — Application & Wireless Configuration | 15 | |
| **Final Score** | **100** | |

**Result:** Pass / Fail (passing score: 70/100)
