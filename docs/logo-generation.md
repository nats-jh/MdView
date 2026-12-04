# MdView 로고 생성

사용 도구: 기본 제공 image_gen 이미지 생성 도구. CLI/API 키 방식은 사용하지 않았다.

원본: `assets/logo.png`

아이콘: `assets/app.ico`, 16, 20, 24, 32, 48, 64, 256px. `tools/make-icon.ps1`이 투명도를 보존해 원본에서 축소한다.

미리보기: `docs/icon-sizes.png`. exe와 정보 창에서 같은 아이콘을 사용한다.

## 생성 프롬프트

Create one final app icon image for MdView, a portable Windows Markdown document reader. Square 1024 x 1024 canvas with real transparent outside background. A refined flat vector-style deep navy rounded square tile, centered, fills roughly 88 percent of the canvas. Inside the tile a crisp white page silhouette with a small folded upper-right corner. On the white page place a bold navy geometric uppercase M at left and a bold simple navy downward arrow at right, an elegantly balanced Markdown symbol. Thick confident strokes, lots of negative space, extremely readable at 16px. Only deep navy #203B63 and pure white, no other accent colors. Professional understated developer tool identity, carefully aligned optical spacing. No small text, no full app name, no border around the image, no mockup, no gloss, no lighting, no gradients, no drop shadow. Output the icon alone, front view, razor-sharp clean shapes.

출력은 1280 x 1280 PNG이며, 실제 생성 결과의 크기를 그대로 원본으로 보관한다.
