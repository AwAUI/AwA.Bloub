# Playground fonts

The desktop and browser samples embed subsets of [Geist](https://github.com/google/fonts/tree/main/ofl/geist), [Geist Mono](https://github.com/google/fonts/tree/main/ofl/geistmono) and [Noto Sans SC](https://github.com/google/fonts/tree/main/ofl/notosanssc). The two Geist faces share [one SIL Open Font License](Geist-OFL.txt). [Noto Sans SC has its own notice](NotoSansSC-OFL.txt). Both notices accompany the sample output.

Geist keeps its variable weights. Geist Mono and Noto Sans SC use weight 400. The Latin fonts cover printable ASCII and `·—…©×°`. The Chinese subset covers the characters used by the sample. When changing Chinese labels, regenerate the subset from the original variable font with fontTools. Keep all characters at or above U+2E80 in the Playground C# sources, including punctuation.
