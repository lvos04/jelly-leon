"""python -m b03h <onderdeel> … — ingang van het B03-016-harnas."""

from __future__ import annotations

import sys


def main(argv: list[str] | None = None) -> int:
    argv = list(sys.argv[1:] if argv is None else argv)
    hulp = ("gebruik: python -m b03h {corpus|guard|baseline|baseline-f2|eval-f2|apparaten|segmenten|diffrun|legacy|"
            "clientmatrix|desktop|rapport|watchtogether|volgmodus|spike-f5s2|qc-recall|voorspelproef|ondertitelbudget} …\n"
            "  corpus        corpusgenerator (recepten F1–F6, manifest, bevriezen, opruimen)\n"
            "  guard         CI-guard testdatalicenties (repo, commitbereik, image, map)\n"
            "  baseline      baselinemetingen tegen stock jellyfin/jellyfin (stock-standaard en stock-best)\n"
            "  baseline-f2   aanbevelingen: dataset, lekbewaking en stockmetingen (B03-030)\n"
            "  eval-f2       klassieke aanbevelingen valideren en offline vergelijken (B03-032)\n"
            "  apparaten     K1–K9 per client en stockprofiel op de bevroren F5-sets (B03-060/JLT-40)\n"
            "  segmenten     meetlat JLT-50 en Intro Skipper-laadproef op lokale testdata\n"
            "  diffrun       differentiële controle-run (twee kopieën van dezelfde datamap)\n"
            "  legacy        derden-client met legacy-headers (wat doet 12.x?)\n"
            "  clientmatrix  rooktest van de clientmatrix (web, UA-simulatie, legacy, Android-emulator)\n"
            "  desktop       gezamenlijke desktop-spike (jellyfin-desktop 2.0.0 onder Xvfb, ruwe CDP)\n"
            "  rapport       baselinebewijs als Markdown-tabel\n"
            "  watchtogether  Watch Together-voormeting S1–S5 op de forkdigest\n"
            "  volgmodus     volgmodus van Watch Together bewijzen met de Android TV-app in de emulator (B03-026, JLT-07)\n"
            "  spike-f5s2    spikes F5-S2 (c) dynamic-range via CDP en (f) stilte-orakel (B03-065)\n"
            "  voorspelproef Watch Together: voorspelling (E19) tegen werkelijke PlaybackInfo, 25 items x 3 browserprofielen (B03-025)\n"
            "  ondertitelbudget  JLT-28: CPU-, geheugen-, lees- en pauzebudget van F3 in het exclusieve meetslot\n"
            "  qc-recall     recall kwaliteitscontrole niveau 1,5 en 2 op T-QC, N-QC en N-QC-rommelig (B03-051/052)")
    if not argv or argv[0] in ("-h", "--help"):
        print(hulp)
        return 0
    onderdeel, rest = argv[0], argv[1:]
    if onderdeel == "corpus":
        from .corpus.generator import main as m
    elif onderdeel == "guard":
        from .guard import main as m
    elif onderdeel == "baseline":
        from .baseline import main as m
    elif onderdeel == "baseline-f2":
        from .baseline_f2 import main as m
    elif onderdeel == "eval-f2":
        from .eval_f2 import main as m
    elif onderdeel == "apparaten":
        from .apparaten import main as m
    elif onderdeel == "segmenten":
        from .segmenten import main as m
    elif onderdeel == "diffrun":
        from .diffrun import main as m
    elif onderdeel == "legacy":
        from .legacy import main as m
    elif onderdeel == "clientmatrix":
        from .clientmatrix import main as m
    elif onderdeel == "desktop":
        from .desktop import main as m
    elif onderdeel == "rapport":
        from .rapport import main as m
    elif onderdeel == "watchtogether":
        from .watchtogether import main as m
    elif onderdeel == "volgmodus":
        from .volgmodus import main as m
    elif onderdeel == "voorspelproef":
        from .voorspelproef import main as m
    elif onderdeel == "spike-f5s2":
        from .spike_f5s2 import main as m
    elif onderdeel == "ondertitelbudget":
        from .ondertitelbudget import main as m
    elif onderdeel == "qc-recall":
        from .qc.recall import main as m
    else:
        print(hulp, file=sys.stderr)
        return 2
    return m(rest)


if __name__ == "__main__":
    sys.exit(main())
