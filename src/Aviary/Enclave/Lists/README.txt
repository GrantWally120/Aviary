Wally Secure Enclave in Aviary reads the lists in this folder. They are compressed (gzip).

  phishing-database.txt.gz   Phishing.Database, active domains   sites reported for phishing
                             https://github.com/Phishing-Database/Phishing.Database
                             Exactly as published, only compressed. MIT License: see
                             LICENSE-phishing-database.txt beside this file.

  popular-sites.txt.gz       Majestic Million                    the most visited names
                             https://majestic.com/reports/majestic-million
                             Creative Commons Attribution 3.0 Unported
                             (https://creativecommons.org/licenses/by/3.0/). Credit: Majestic.
                             Changed by Aviary: only the names from the top 100,000 rows.
                             It stops nothing: it keeps one bad page from blocking a whole
                             well-known site.

lists.json says on which day each one was downloaded. Aviary does not download them itself:
a newer Aviary brings newer ones. A site can be on the list by mistake, and most harmful
sites are too new to be on any list.
