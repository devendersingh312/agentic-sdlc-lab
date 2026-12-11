# Offline registration password screening

The pinned source is the SecLists 2025.3 copy of the UK National Cyber Security Centre’s
2019 list of passwords frequently observed in breaches, compiled from Have I Been Pwned data.

- [SecLists source at revision `8a7c5daa498962e240a52c9b29164174478ffe78`](https://github.com/danielmiessler/SecLists/blob/8a7c5daa498962e240a52c9b29164174478ffe78/Passwords/Common-Credentials/100k-most-used-passwords-NCSC.txt)
- [SecLists MIT notice](LICENSE.SecLists.txt)
- [NCSC publication](https://www.ncsc.gov.uk/news/most-hacked-passwords-revealed-as-uk-cyber-survey-exposes-gaps-in-online-security)
- [Have I Been Pwned terms](https://haveibeenpwned.com/TermsOfUse)

The SHA-256 of the 96,507-line upstream file is
`0f379fde21f799d20b8e54bcdb7fd6d6a1e6b1bc25f1c4d91920c3db418cf4ed`.
Split the UTF-8 bytes on LF, remove a trailing CR from each line and discard the
empty element after the final LF. Add the product-specific screening entries
`DocFlowPassword`, `DocFlowPassword123` and `WelcomeToDocFlow`.
Hash each complete entry with SHA-256, sort and deduplicate the 32-byte digests,
then concatenate them. The 96,510 digests in `passwords.sha256.bin` have artifact checksum
`e8709bcd516d611ac09158bde186121d3f0946feb7504a09217a490eab2ab585`.
Keep the checksum in `PasswordPolicy.cs` in sync when updating the artifact.
