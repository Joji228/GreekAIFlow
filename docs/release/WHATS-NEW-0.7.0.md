# Greek AI Flow 0.7.0

**Drop-down lists for the models.** Under Models, the keyboard model and the spelling model each have their own list. Pick one and it is used at once; pick one you do not have and it downloads first, then takes over.

**Fix typos is stricter.** It now changes correct words only slightly more often than with it off (before, about twice as often). The price is that it catches fewer typos: in our tests 59 of 100 with Epsilon 2 Spellcheck (before 69, off 43) and 47 with Epsilon 1.1 Spellcheck (before 64, off 14). It takes about 2 ms longer per word, and is still off unless you turn it on.

Your models and settings stay as they are.
