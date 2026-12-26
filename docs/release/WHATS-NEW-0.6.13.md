# Greek AI Flow 0.6.13

Much faster. Earlier releases were built in a way that left out the processor's fast math, so the models ran several times slower than in our tests. On slower PCs or longer words the app then gave up: a word typed on the wrong keyboard stayed as it was, or a spelling fix never came.

That is fixed, with the same models and the same answers. Processors with AVX2 (most PCs from about 2013 on) get an extra step of speed; older ones keep working.

This also makes the developer mode's new typo search work: before, it ran out of time on nearly every word.

**Download `GreekAIFlow-win-x64.zip` below** and unzip it anywhere. Inside the folder `GreekAIFlow-0.6.13`, run `GreekAIFlow-0.6.13.exe`. If you already have Greek AI Flow, About → **Update** installs it and keeps your settings.
