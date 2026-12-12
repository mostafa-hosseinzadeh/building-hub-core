# Access

`common-passwords.txt` lists passwords that are refused even though they are long enough (docs/security/README.md).
It holds the entries of 10 or more characters from the first 1,000,000 lines of
`xato-net-10-million-passwords-1000000.txt` in [SecLists](https://github.com/danielmiessler/SecLists)
(`Passwords/Common-Credentials`, MIT licence; the underlying list was released to the public domain by Mark Burnett),
in lower case, de-duplicated and sorted. Shorter entries are left out because the minimum length already refuses them.

Regenerate:

```sh
awk 'length($0)>=10 && length($0)<=64' xato-net-10-million-passwords-1000000.txt | tr 'A-Z' 'a-z' | LC_ALL=C sort -u > common-passwords.txt
```
