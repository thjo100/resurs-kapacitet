# Lathund: kompetenser, kompetensmatrisen, kompetensplaner och roller (PDF)

[`lathund-kompetenser.pdf`](lathund-kompetenser.pdf) är 25 sidor A4 liggande. Den visar steg för steg hur kompetenser, kompetensmatrisen och kompetensplanerna fungerar och vad varje roll kan göra. Skärmbilderna kommer från demoläget, med demodatan (Kalle Anka, Pia Planerare, trädet Systemutvecklare). Pilar, numrerade förklaringar och förstoringar ritas ovanpå.

## Bygga om

Gör det när appen har ändrats, så att bilderna stämmer. Kräver Node, Playwright med Chromium, Python med Pillow och demobygget:

```bash
cd frontend && npm run build:demo
```

```bash
cd docs/lathund && node capture.cjs && python3 trim.py && node build.cjs && node pdf.cjs
```

`node capture.cjs m-` tar om bara bilderna vars namn börjar med `m-` (kör `trim.py` efteråt). `pdf.cjs` skriver ut sidor som hamnar utanför sidan och lägger en PNG per sida i `pages/` för granskning. Kopiera sedan `lathund.pdf` till `lathund-kompetenser.pdf`.

| Fil | Innehåll |
|---|---|
| `capture.cjs`, `lib.cjs` | Loggar in i demon som kalle, planerare och admin och tar skärmbilderna till `shots/` med mål i `meta.json`. |
| `build.cjs` | Sidorna och texterna. Varje bild har förklaringar (`notes`), förstoringar (`zooms`) och ev. beskärning (`crop`), i bildens punkter. |
| `engine.js`, `style.css` | Ritar pilar, rutor och förstoringar i webbläsaren, och sidlayouten. |
| `pdf.cjs` | Skriver `lathund.pdf` med Chromium. |
| `grid.py` | Rutnät på en skärmbild (`python3 grid.py k-person`) för att läsa av koordinater. |
