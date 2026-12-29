# Greek AI Flow 0.7.3

**Fix typos catches more mistakes.**

- With **Fix typos** on, a word that is not in a list of Greek words is now corrected more readily. In tests it fixes 63 of 100 typos with Epsilon 2 Spellcheck (59 before), and 53 with Epsilon 1.1 Spellcheck (47 before).
- Now and then it picks the wrong word, or modernises an old form (εδούλευα becomes δούλευα).
- The list is made from Greek Wikipedia. It suggests no words; it only decides how careful to be.

Fix typos is still off unless you turn it on. Everything else works as before, and your models and settings stay as they are.
