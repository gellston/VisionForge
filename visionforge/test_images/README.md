# 테스트 이미지

실제 산업 검사 영상으로 매칭/검출을 시험하기 위한 이미지 모음입니다.
전부 **MVTec Software GmbH**가 공개한 공개 데이터셋에서 가져왔습니다.

## 파일 목록

| 파일 | 출처 데이터셋 | 카테고리 | 특징 |
| --- | --- | --- | --- |
| `mvtec_loco_pushpins_000.png` | MVTec LOCO AD | pushpins | **물체 여러 개** — 투명 케이스에 핀이 격자로 배치, 각기 다른 회전각. **다중 검출 테스트에 사용** |
| `mvtec_loco_pushpins_001.png` | MVTec LOCO AD | pushpins | 위와 동일 구조의 다른 프레임 |
| `mvtec_loco_pushpins_002.png` | MVTec LOCO AD | pushpins | 위와 동일 구조의 다른 프레임 |
| `mvtec_ad_pill_000.png` | MVTec AD | pill | 단일 알약, 검정 배경. 실사진 노이즈/그라디언트 테스트용 |
| `mvtec_ad_pill_001.png` | MVTec AD | pill | 위와 동일 |
| `mvtec_ad_pill_002.png` | MVTec AD | pill | 위와 동일 |
| `mvtec_ad_metal_nut_000.png` | MVTec AD | metal_nut | 단일 금속 너트, 검정 배경 |
| `mvtec_ad_metal_nut_001.png` | MVTec AD | metal_nut | 위와 동일 |

이미지 크기: pushpins `1700×1000`, pill/metal_nut `900~1000px` 대.
픽셀 값과 파일 내용은 원본 그대로이며, **파일명만 이 저장소 규칙에 맞게 바꿨습니다.**

## 출처

**MVTec LOCO AD** — Logical Anomaly Detection Dataset
- 제공: MVTec Software GmbH (https://www.mvtec.com/)
- 데이터셋 페이지: https://www.mvtec.com/company/research/datasets/mvtec-loco-ad
- 받은 경로: Hugging Face 미러 `Rafa612/mvtec_loco` — `pushpins/train/good/{000,001,002}.png`

**MVTec AD** — MVTec Anomaly Detection Dataset
- 제공: MVTec Software GmbH
- 데이터셋 페이지: https://www.mvtec.com/company/research/datasets/mvtec-ad
- 받은 경로: Hugging Face 미러 `foersben/mvtec-ad` — `pill/train/good/{000,001,002}.png`,
  `metal_nut/train/good/{000,001}.png`

원본에서 그대로 받아 `train/good`(불량 없는 정상 이미지)만 골랐습니다.

## 라이선스

**CC BY-NC-SA 4.0** — https://creativecommons.org/licenses/by-nc-sa/4.0/

- **표시 (Attribution):** MVTec Software GmbH, MVTec LOCO AD / MVTec AD.
  데이터셋 페이지 링크는 위 출처 항목에 있습니다.
- **비상업적 (NonCommercial):** 상업적 용도로는 사용할 수 없습니다. 이 저장소의
  테스트·검증 용도에 쓰입니다.
- **동일조건변경허락 (ShareAlike):** 이 이미지들을 재배포·수정할 경우 같은
  라이선스로 공개해야 합니다.
- **변경 여부:** 파일명만 바꿨고 이미지 데이터 자체는 변경하지 않았습니다.

재배포 시에도 위 조건이 그대로 적용되므로, 이 폴더를 다른 저장소로 옮길 때는
이 README와 출처·라이선스 표기를 함께 옮기세요.

## 사용법

### UI 데모 (`visionforge/wpf_demo`)
1. 앱 실행 → **검출** 탭 → `이미지 열기`
2. `mvtec_loco_pushpins_000.png` 선택
3. `템플릿 영역 지정` 후 핀 하나가 든 칸을 드래그 (예: `120×120` 정도)
4. `템플릿 적용` → `검출 실행`

핀이 여러 개 든 격자 이미지이므로 여러 개의 사각형이 표시됩니다.
실측 결과(Release x64, `minimum_score=0.55`, `candidate_count=64`, `max_matches=64`):

```
템플릿 @(710,363) 120×120 → 25건
  score 0.8265 ~ 1.0000
  회전각 0° / ±90° / ±180° / ±85° / ±95°
  좌표가 8열 × 6행 격자에 정확히 대응
```

실사진은 합성 이미지보다 점수가 낮으므로 `minimum_score`를 기본 `0.7`보다
낮게(0.55 정도) 잡아야 합니다. `candidate_count`와 `max_matches`도 물체 수만큼
키워야 검출 수가 늘어납니다.

### 자동 테스트
아직 이 이미지를 읽는 자동 테스트는 없습니다. 추가할 때는 이 폴더가 없으면
건너뛰도록 작성해 주세요(라이선스상 선택적 참고 자료입니다).
