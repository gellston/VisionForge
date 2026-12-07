# VisionForge

C++17 이미지 및 형상 매칭(shape matching) 라이브러리입니다.

매칭 알고리즘은 한 대분류(shape matching: 템플릿과 원본의 도형을 대조하는 계열) 안에 두 구현으로 나뉩니다.

| 대분류 | 하위 구현 | 클래스 | 원리 |
| --- | --- | --- | --- |
| `shape matching` | gradient correlation | `visionforge::v1::shape_matching::gradient_matching::gradient_matcher` | 방향별 그래디언트 값을 대조 |
| `shape matching` | distance transform | `visionforge::v1::shape_matching::gradient_matching::chamfer_matcher` | 엣지까지의 거리(챔퍼 거리)를 대조 |

이미지 API는 `visionforge::v1`, 매칭 API는 `visionforge::v1::shape_matching::gradient_matching` 네임스페이스에 있습니다.

## DLL 연결

1. Visual Studio 2026에서 [`visionforge/visionforge.sln`](visionforge/visionforge.sln)을 열고 사용할 구성의 `image` 프로젝트를 빌드합니다.
2. 사용하는 프로젝트의 추가 포함 디렉터리에 `visionforge/image/` 폴더를 지정합니다. 배포할 때는 `image.hpp`와 `export.hpp`를 함께 제공합니다.
3. 생성된 `image.lib`를 연결하고, 같은 구성의 `image.dll`을 실행 파일 옆에 배치합니다. x64 빌드 결과는 `visionforge/x64/Debug/` 또는 `visionforge/x64/Release/`에 생성됩니다.
4. DLL과 사용하는 프로그램의 아키텍처, Debug·Release 구성, 런타임 라이브러리를 맞춥니다. Release는 `/MD`, Debug는 `/MDd`를 사용합니다.

같은 솔루션에서는 `image_tests`처럼 `image` 프로젝트를 참조할 수 있습니다.
`visionforge_building_library`는 DLL을 빌드할 때만 사용하는 매크로이므로 사용하는 프로그램에는 정의하지 않습니다.

## image

헤더: [`visionforge/image/image.hpp`](visionforge/image/image.hpp)

| API                             | 설명                                |
| ------------------------------- | --------------------------------- |
| `image()`                       | 빈 이미지 생성                          |
| `image(width, height, channel)` | 버퍼를 생성하고 모든 바이트를 0으로 초기화          |
| `width()`                       | 가로 픽셀 수                           |
| `height()`                      | 세로 픽셀 수                           |
| `channel()`                     | 픽셀당 채널 수                          |
| `stride()`                      | 한 행의 바이트 수: `width() * channel()` |
| `data()`                        | 수정 가능한 픽셀 버퍼 시작 주소                |
| `data() const`                  | 읽기 전용 픽셀 버퍼 시작 주소                 |

채널당 1바이트이며, 각 픽셀의 채널은 연속으로 배치합니다. 행 패딩은 없고 RGB·BGR 등의 채널 의미는 지정하지 않습니다.
좌표 `(x, y)`의 채널 `c`는 `data()[y * stride() + x * channel() + c]`로 접근합니다. 좌표와 채널의 범위 검사는 호출자가 수행합니다.

복사하면 버퍼도 독립적으로 복사합니다. 이동된 원본과 기본 생성된 이미지는 크기·채널·stride가 0이고 `data()`는 `nullptr`입니다.
`data()`의 메모리는 직접 해제하지 않습니다. 객체가 파괴되거나 대입으로 버퍼가 교체되면 기존 포인터는 무효가 됩니다. 이동한 버퍼는 이동 대상 객체가 관리합니다.

크기와 채널은 모두 0보다 커야 합니다. 0을 전달하면 `std::invalid_argument`, 크기 곱셈이 `std::size_t` 범위를 넘으면 `std::length_error`가 발생합니다. 버퍼 크기나 메모리 부족에 따른 표준 컨테이너의 할당 관련 예외도 발생할 수 있습니다.

## 이미지 연산

`resize()`와 `crop()`은 `const` 멤버 함수이며 원본을 유지하고 독립된 픽셀 버퍼의 `image`를 반환합니다.
반환값을 변수에 저장하거나 대입해 사용합니다. 모든 채널 수를 지원하며 결과의 채널 수는 원본과 같습니다.

```cpp
auto resized = source.resize(640, 480);  // 기본 bilinear 보간
auto nearest = source.resize(320, 240,
    visionforge::v1::resize_interpolation::nearest);
auto roi = source.crop(10, 20, 100, 80);  // x, y, width, height
```

| 멤버 함수 | 설명 |
| --- | --- |
| `resize(width, height, interpolation)` | 지정한 픽셀 크기로 확대 또는 축소 |
| `crop(x, y, width, height)` | 좌상단 `(x, y)`에서 지정한 크기의 영역을 복사 |

`resize_interpolation::bilinear`가 기본값이며, 픽셀 중심을 기준으로 채널별 선형 보간하고 영상 경계에서는 가장자리 픽셀을 사용합니다.
`resize_interpolation::nearest`는 최근접 픽셀을 선택하므로 마스크나 레이블 영상의 값을 유지할 때 사용할 수 있습니다.
색상과 알파를 포함해 모든 채널을 독립적으로 처리합니다.

크기 인자는 모두 0보다 커야 합니다. `crop()`의 영역은 영상 안에 완전히 들어와야 하며, 바깥으로 넘어가는 부분을 자동으로 잘라내지 않습니다.
빈 이미지나 이동된 원본에서 호출하면 `std::logic_error`, 0 크기나 잘못된 보간 값에는 `std::invalid_argument`, 범위를 벗어난 crop 영역에는 `std::out_of_range`가 발생합니다.
결과 버퍼 크기 초과나 메모리 부족에 따른 생성·할당 예외도 발생할 수 있습니다.

## 스마트 포인터

| 타입                          | 정의                             |
| --------------------------- | ------------------------------ |
| `image::shared_image`       | `std::shared_ptr<image>`       |
| `image::shared_const_image` | `std::shared_ptr<const image>` |
| `image::unique_image`       | `std::unique_ptr<image>`       |

`shared_const_image`는 해당 포인터를 통한 수정을 제한합니다. 같은 객체를 가리키는 `shared_image`에서는 수정할 수 있습니다.

## 사용 예제

```cpp
#include "image.hpp"
#include <memory>

int main()
{
    visionforge::v1::image::shared_image shared =
        std::make_shared<visionforge::v1::image>(640, 480, 3);
    visionforge::v1::image::shared_const_image readonly = shared;
    visionforge::v1::image::unique_image unique =
        std::make_unique<visionforge::v1::image>(640, 480, 1);

    // (10, 20) 픽셀의 첫 번째 채널
    shared->data()[20 * shared->stride() + 10 * shared->channel()] = 255;

    // 독립된 버퍼로 복사
    visionforge::v1::image copied = *readonly;
    copied.data()[0] = 128;
    unique->data()[0] = 64;
}
```

## gradient_matcher (shape_matching)

헤더: [`visionforge/shape_matching/shape_matching.hpp`](visionforge/shape_matching/shape_matching.hpp)

템플릿과 원본 이미지에서 gradient 방향이 일치하는 위치와 회전을 찾아 가장 높은 점수의 결과 한 개를 반환합니다.
솔루션의 `shape_matching` 프로젝트를 빌드하면 `shape_matching.dll`과 `shape_matching.lib`가 생성됩니다.
`image`(`visionforge::v1`)와는 별도로 `visionforge::v1::shape_matching` 네임스페이스를 사용합니다.

사용하는 프로젝트의 추가 포함 디렉터리에 `visionforge/image/`와 `visionforge/shape_matching/`를 지정하고, `image.lib`와 `shape_matching.lib`를 연결합니다.
실행 파일 옆에 같은 구성의 `image.dll`, `shape_matching.dll`을 배치합니다.
헤더를 배포할 때는 `image.hpp`, `export.hpp`, `shape_matching.hpp`, `shape_matching_export.hpp`를 함께 제공합니다.
`visionforge_building_shape_matching`은 DLL 빌드 전용이므로 사용하는 프로그램에는 정의하지 않습니다.

```cpp
#include "shape_matching.hpp"

// 찾은 객체 전부를 점수 내림차순으로 돌려줍니다. 빈 벡터면 아무것도 없습니다.
std::vector<visionforge::v1::shape_matching::gradient_match_result> find_shape(
    const visionforge::v1::image& template_image,
    const visionforge::v1::image& source)
{
    visionforge::v1::shape_matching::gradient_match_options options;
    options.pyramid_levels = 3;             // 원본 포함: 원본, 1/2, 1/4
    options.rotation_min_degrees = -45.0;
    options.rotation_max_degrees = 45.0;
    options.rotation_step_degrees = 5.0;
    options.minimum_score = 0.7;

    visionforge::v1::shape_matching::gradient_matcher matcher(options);
    matcher.set_template(template_image);   // 픽셀 데이터가 채워진 템플릿
    return matcher.match(source);
}
```

같은 템플릿으로 여러 영상을 검사하려면 `gradient_matcher`를 유지하고 `match()`를 반복 호출합니다.
`set_template()`은 특징을 내부에 저장하므로 입력 템플릿의 수명에 의존하지 않습니다.

### 옵션

| `gradient_match_options`   | 기본값      | 설명                                         |
| ----------------------- | -------- | ------------------------------------------ |
| `pyramid_levels`        | `3`      | 원본을 포함한 피라미드 레벨 수. 1~16           |
| `rotation_min_degrees`  | `-180.0` | 탐색 시작 각도                                   |
| `rotation_max_degrees`  | `180.0`  | 탐색 종료 각도                                   |
| `rotation_step_degrees` | `5.0`    | 회전 후보 간격. 0보다 커야 함                         |
| `minimum_score`         | `0.7`    | 일치 판정에 필요한 원본 해상도의 점수. 0 초과, 1 이하          |
| `gradient_threshold`    | `8.0`    | Sobel gradient를 8로 나눈 크기의 하한. 0 초과, 255 이하 |
| `maximum_features`      | `512`    | 레벨별 템플릿 특징 수 상한. 4~4096                    |
| `candidate_count`       | `32`     | 다음 레벨로 전달할 후보 수 상한. 1~256                  |
| `refine_position_radius`| `2`      | 각 후보를 재탐색할 반경(px). 0~256. 0이면 위치 보정 생략     |
| `refine_angle_steps`    | `1`      | 각 후보를 재탐색할 각도 스텝 수. 0~4094. 0이면 각도 보정 생략 |
| `edge_count_threshold`  | `0`      | 첫 스캔의 엣지 필터 막대. 0~1000000                          |
| `direct_refine`         | `false`  | 코스 스캔 결과를 최종 레벨로 한 번에 홉. 빠르지만 부정확              |
| `max_matches`           | `8`      | `match()`가 리턴할 최대 객체 수. 점수 내림차순, 1이면 단일 결과          |
| `nms_radius`            | `0`      | NMS 중심 반경(px). 0이면 템플릿 대각선의 절반 자동 계산                |
| `nms_angle_degrees`     | `30.0`   | 이 각도 차 이내면 같은 객체로 보고 억제. 0 초과, 360 이하             |

각도는 도 단위이며 화면 좌표에서 시계 방향이 양수입니다.
범위는 -360~360도 안에 있어야 하고, 시작값은 종료값 이하여야 하며, 전체 범위는 360도를 넘을 수 없습니다.
첫 번째(가장 저해상도) 스캔은 **적분이미지 사전 필터**를 거칩니다. 후보의 회전된 템플릿 바운딩 박스 안에 있는 엣지 픽셀 수를 네 번의 읽기로 세어,
그 수가 `edge_count_threshold`보다 적으면 스코어를 계산하지 않고 후보에서 제외합니다.
박스에 엣지가 하나도 없으면 모든 특징이 정확히 0점을 받아 스코어가 0이 되므로 제외해도 결과가 동일합니다(증명된 경로).
다만 이 필터는 **희소한 엣지 맵에서만 이득**입니다. 엣지가 조밀한 맵(원본 해상도의 노이즈 이미지 등)에서는 박스에
엣지가 항상 들어 있어 검사비만 들고 아무것도 걸러내지 못하므로, `edge_count_threshold = 0`인 기본값에서는
엣지 밀도를 재서 필터를 자동으로 끕니다(결과는 항상 동일합니다).
`edge_count_threshold`를 0보다 크게 지정하면 **밀도와 무관하게 항상 적용**되며, 이는
**속도를 위해 재현율을 거는 거래**라서 너무 높이면 실제 매치까지 걸러낼 수 있습니다.

`refine_position_radius`와 `refine_angle_steps`는 각 레벨에서 후보 한 개당 스코어를 `(2*반경+1)^2 * (2*스텝+1)`회 계산하게 하므로,
키우면 탐색 정밀도와 시간이 함께 늘어납니다. 0으로 줄이면 코스 레벨의 결과를 그대로 이어받아 가장 빠르지만,
코스 레벨이 정답에 못 미치면 보정할 기회가 없어 정확도가 떨어집니다.
시작값과 종료값을 같게 지정하면 해당 각도만 검색합니다.
간격이 범위를 정확히 나누지 못해도 종료 각도를 검색합니다. 한 바퀴의 양 끝처럼 같은 방향인 후보는 중복 제거합니다.
각도 후보 수는 최대 4096개이며 실수 옵션은 모두 유한한 값이어야 합니다.

`pyramid_levels`가 2 이상이면 가장 작은 레벨에서 위치·각도 후보를 찾고, 후보 좌표를 상위 해상도로 환산해 그 주변의 좁은 범위만 다시 탐색합니다.

`direct_refine = true`로 주면 이 과정에서 **중간 레벨을 건너뜁니다** — 코스 스캔의 후보를
`2^(pyramid_levels-1)`배 환산해 **가장 높은 해상도 레벨로 바로 이동**하고, 보정은 한 번만 합니다.
`pyramid_levels - 1`회였던 refine 단계가 1회로 줄어 **약 1.6배 빠릅니다**(3레벨 기준).

대신 코스 레벨의 위치 오차(최종 레벨 기준 `2^(pyramid_levels-1)`픽셀)가 중간에 좁혀지지 않으므로
**정확도가 떨어집니다**. 매치가 놓치기 시작하면 `refine_position_radius`를 키워서
오차 범위를 넓히세요.
이 과정을 원본 해상도까지 반복하며, 최종 위치와 점수는 원본에서 계산합니다. 후보 수를 제한하므로 전체 탐색과 결과가 다를 수 있습니다.
`pyramid_levels=1`이면 원본에서 전체 탐색합니다. 별도의 coarse-to-fine 옵션 없이 레벨 수로 탐색 방식을 결정합니다.
Gaussian 필터는 피라미드를 축소할 때 앨리어싱을 줄이는 용도로만 사용합니다.
회전은 지정한 각도 후보에서 선택하며, 크기 변화와 연속적인 세부 각도 보정은 지원하지 않습니다.

### 입력과 결과

입력은 최소 3x3 크기의 1·3·4채널 이미지입니다.
3·4채널은 앞의 세 채널 평균을 명도로 사용하고 네 번째 채널은 무시합니다.
템플릿은 사용하는 모든 피라미드 레벨에서 최소 5x5여야 하며, 레벨마다 임계값을 넘는 gradient 특징이 최소 4개 필요합니다.
작거나 특징이 약한 템플릿은 `pyramid_levels` 또는 `gradient_threshold`를 낮춰 사용합니다.
탐색 시 회전된 템플릿의 전체 사각형이 원본 영상 안에 들어와야 합니다.

| `gradient_match_result` | 설명                                    |
| -------------------- | ------------------------------------- |
| `found`              | 최종 점수가 `minimum_score` 이상이면 `true`    |
| `x`, `y`             | 원본 영상에서 템플릿 중심 좌표. `found=true`일 때 사용 |
| `angle_degrees`      | 선택된 회전 각도. `found=true`일 때 사용         |
| `score`              | 0~1의 gradient 방향 일치 점수                |
| `top_left`, `top_right` | 회전된 템플릿의 좌상단·우상단 좌표 (`gradient_match_point`) |
| `bottom_left`, `bottom_right` | 회전된 템플릿의 좌하단·우하단 좌표 (`gradient_match_point`) |

`match()`는 **찾은 객체 전부**를 `std::vector<gradient_match_result>`로 반환합니다. 점수가 높은 순이며,
비어 있으면 아무것도 찾지 못한 것입니다. 각 원소는 이미 `minimum_score`를 통과했으므로 `found`는 항상 `true`입니다.

한 오브젝트가 여러 위치·각도로 중복 검출되는 것을 막기 위해 **비최대 억제(NMS)**를 적용합니다.
후보가 이미 리턴된 결과의 **중심에서 `nms_radius` 이내이고 각도 차이가 `nms_angle_degrees` 이내**면
같은 객체로 보고 버립니다.

- `nms_radius = 0`이면 템플릿 대각선의 절반(중심에서 모서리까지 거리)이 됩니다 — 템플릿 크기에 자동으로 따릅니다.
- **각도가 크게 다르면 다른 객체로 봅니다.** 같은 자리에 있지만 `nms_angle_degrees`를 넘게 돌아간 모양은
  별개의 객체로 남습니다. 두 조건(거리 **그리고** 각도)을 모두 만족할 때만 억제합니다.
- 각도는 ±180°에서 접힙니다 — 175°와 −175°는 10° 차이입니다.

```cpp
auto matches = matcher.match(source);
for (const auto& m : matches)
    std::cout << m.x << ',' << m.y << " @" << m.angle_degrees << " score=" << m.score << '\n';

gradient_match_options options;
options.max_matches = 1;      // 예전처럼 최고 1개만
options.nms_radius = 40;       // 손으로 지정한 중심 반경
options.nms_angle_degrees = 10.0;   // 10° 이내만 같은 객체로 취급
```

네 꼭짓점의 `x`, `y`는 원본 영상의 실수 픽셀 좌표이며 `found=true`일 때 사용합니다.
템플릿의 `(0, 0)`부터 `(width - 1, height - 1)`까지의 픽셀 중심 사각형을 탐지 각도로 회전한 결과입니다.
꼭짓점 이름은 회전 전 템플릿 기준으로 유지합니다.
사각형을 그릴 때는 `top_left → top_right → bottom_right → bottom_left → top_left` 순서로 연결합니다.
결과 구조체의 크기가 변경되었으므로 DLL과 호출 프로그램을 함께 다시 빌드해야 합니다.

점수는 회전된 템플릿과 원본 gradient의 정규화 내적을 평균한 값입니다.
사라지거나 방향이 반대인 특징은 0점으로 계산합니다. 밝기 대비가 반전된 모양을 같은 모양으로 취급하지 않습니다.
위치는 픽셀 간격으로 검색하며, 짝수 크기 템플릿의 중심 좌표는 소수점을 포함할 수 있습니다.

`has_template()`으로 등록 여부, `options()`로 생성 시 지정한 옵션을 확인할 수 있습니다.
`clear_template()`은 등록한 템플릿을 제거합니다.
등록 전에 `match()`를 호출하면 `std::logic_error`, 잘못된 옵션·입력·템플릿에는 `std::invalid_argument`가 발생합니다.
새 템플릿 등록에 실패하면 기존 템플릿을 유지합니다.

### 회전된 템플릿 모서리

`rotated_template_corners()`는 등록한 템플릿을 각 후보 각도로 회전한 모서리 좌표를 반환합니다.
탐색에 사용하는 순서 그대로 각도 한 개당 항목 하나이며, 템플릿이 없으면 빈 목록입니다.

| `gradient_rotation_corners` | 설명                                          |
| ------------------------ | ------------------------------------------- |
| `angle_degrees`          | 이 모서리가 대응하는 회전 각도                        |
| `top_left`, `top_right`  | 회전된 좌상단·우상단 좌표 (`gradient_match_point`)         |
| `bottom_left`, `bottom_right` | 회전된 좌하단·우하단 좌표 (`gradient_match_point`)    |

좌표는 **원본 영상이 아니라 템플릿 중심 기준**입니다. 어느 영상 위에 그릴지 정하려면 중심 좌표를 더합니다.

```cpp
const auto boxes = matcher.rotated_template_corners();   // 각도마다 1항목
for (const auto& box : boxes)
{
    // box.angle_degrees 로 각도 확인, 중심 (cx, cy)에 그릴 때:
    const double left   = cx + box.top_left.x;
    const double top    = cy + box.top_left.y;
    const double right  = cx + box.bottom_right.x;
    const double bottom = cy + box.bottom_right.y;
}
```

`gradient_match_result`의 네 꼭짓점은 이미 원본 영상 좌표로 번역된 값이라 그대로 그릴 수 있고,
`rotated_template_corners()`의 항목에 중심을 더하면 같은 좌표가 됩니다.

### 캐시 동작

`set_template()`은 템플릿 피라미드의 모든 레벨에 대해 **회전된 특징·바운딩 박스·모서리를 미리 계산**해 보관합니다.
옵션은 생성 후 변경할 수 없으므로 각도 목록도 고정이라, 계산 결과를 `match()`가 끝까지 재사용합니다.
따라서 같은 템플릿으로 `match()`를 여러 번 호출할 때 회전 계산 비용은 발생하지 않습니다.
`clear_template()`은 이 캐시도 함께 비웁니다.

메모리는 레벨 수 × 각도 수 × 특징 수에 비례합니다. 기본 옵션(3레벨, 72각도, 특징 최대 512)에서
레벨당 최대 약 1.1 MiB이므로, `maximum_features`를 크게 올리면 캐시 크기도 그만큼 커집니다.

스마트 포인터 별칭은 `gradient_matcher::shared_gradient_matcher`, `shared_const_gradient_matcher`, `unique_gradient_matcher`입니다.

### 템플릿 저장/불러오기

`save(path)`는 `set_template()`이 계산한 결과를 통째로 파일로 씁니다 — **옵션, 레벨별 템플릿 특징,
회전 캐시 전부**입니다. `load(path)`를 호출한 매처는 `set_template()`을 다시 할 필요 없이 바로
매칭을 시작하며, `has_template()`도 `true`가 됩니다.

```cpp
gradient_matcher matcher(options);
matcher.set_template(template_image);
matcher.save("template.vfm");          // 옵션 + 템플릿 특징 + 회전 캐시

gradient_matcher restored;                // 기본 옵션
restored.load("template.vfm");         // 파일의 옵션으로 교체됨
auto matches = restored.match(source);  // set_template() 없이 바로 동작 (벡터)
```

- **원본 템플릿 이미지는 포함되지 않습니다.** `set_template()`이 원본 픽셀을 보관하지 않으므로,
  파일에 들어가는 건 추출된 특징뿐입니다. 원본이 필요하면 따로 보관하세요.
- **형식은 고정폭 + little-endian**이라 x64에서 쓴 파일을 x86에서 읽을 수 있습니다.
  `size_t`가 두 아키텍처에서 크기가 달라 구조체를 통째로 덤프하는 방식은 쓰지 않습니다.
- **옵션은 파일 값으로 대체**됩니다. `load()` 후 `options()`는 파일의 값을 반환합니다.
- **실패 시 자기 상태는 그대로입니다.** 새 상태를 전부 파싱·검증한 뒤에 마지막에 swap하므로,
  잘못된 파일은 `std::runtime_error`를 던지고 매처는 이전 상태를 유지합니다.
  검증 항목: 매직·버전, 옵션 유효성(`validate_options`), 레벨 수 = `pyramid_levels`,
  각도 수 = 회전 범위 기준 개수, 비정상 크기 카운트 거부.
- `save()`는 템플릿이 없으면 `std::logic_error`를 던집니다.

```cpp
// 파일 크기 예: 3레벨 · 72각도 · 특징 최대 512 → 약 184 KB
```

## chamfer_matcher (shape_matching)

헤더: [`visionforge/shape_matching/chamfer_matching.hpp`](visionforge/shape_matching/chamfer_matching.hpp)

같은 `shape_matching` 대분류의 **거리변환(distance transform)** 구현입니다. 템플릿을
**엣지(윤곽) 점 집합**으로 등록하고, 원본을 `visionforge::utils::distance_image`(정확한 유클리드
거리변환, O(높이×너비))로 바꾼 뒤, "회전시킨 템플릿 점들이 소스 엣지에서 평균 몇 px
떨어져 있는가"로 점수를 매깁니다.

`gradient_matcher`와 같은 `shape_matching.dll` 안에 들어 있습니다(네임스페이스
`visionforge::v1::shape_matching`, 같은 프로젝트). 포함·연결·배포 방법은 gradient 절과 같습니다.

### 점수

```
score = 1 − (템플릿 점들의 평균 거리 / maximum_distance)      // 0..1, 1이 완벽 일치
```

`maximum_distance`(기본 4px) 안에서만 구분하므로 결과 표·`minimum_score`·NMS·`max_matches`가
gradient 매칭과 **똑같은 규칙**으로 동작합니다. 소스에 엣지가 하나도 없으면 빈 결과입니다.

### 예제

```cpp
#include "chamfer_matching.hpp"

namespace sm = visionforge::v1::shape_matching;

std::vector<sm::chamfer_match_result> find_chamfer(
    const visionforge::v1::image& template_image,
    const visionforge::v1::image& source)
{
    sm::chamfer_match_options options;
    options.maximum_distance = 4.0;        // 이 평균 거리에서 점수 0
    options.rotation_min_degrees = -30.0; // 회전이 없으면 범위를 줄여 속도 확보
    options.rotation_max_degrees = 30.0;

    sm::chamfer_matcher matcher(options);
    matcher.set_template(template_image); // 엣지 점 + 각도 캐시 계산
    return matcher.match(source);
}
```

### 옵션

| `chamfer_match_options` | 기본값 | 설명 |
| --- | --- | --- |
| `pyramid_levels` | `3` | 거리장 탐색 피라미드 레벨 수. 1~16. 1이면 원본 거리장 전 탐색 |
| `rotation_min_degrees` / `rotation_max_degrees` / `rotation_step_degrees` | `-180` / `180` / `5.0` | 회전 후보. 규칙은 gradient와 동일(양 끝 포함·중복 제거) |
| `minimum_score` | `0.7` | 통과 점수. 0 초과, 1 이하 |
| `maximum_distance` | `4.0` | 정규화 한계(px). 평균 거리가 이 값이면 점수 0 |
| `edge_threshold` | `0.0` | 이진화 임계값. 0=Otsu 자동, 1~255 고정 |
| `maximum_points` | `1024` | 템플릿 엣지 점 상한(균등 디시메이션). 점=연산량, 속도의 핵심 |
| `scan_points` | `128` | 코스 탐색 시 쓰는 점 수. 최종 점수는 전체 점으로 |
| `search_step` | `1` | 코스 스캔 간격(px). 제곱으로 위치 수 감소. refine 반경이 간격의 절반 이상이어야 함 |
| `angle_scan_step` | `1` | 코스 각도 간격. `refine_angle_steps`가 절반 이상이어야 함 |
| `candidate_count` | `32` | 리파인으로 넘길 코스 후보 수 |
| `refine_position_radius` / `refine_angle_steps` | `2` / `1` | 레벨마다 후보 주변 재탐색 창(px / 각도 스텝 수) |
| `max_matches` | `8` | 최대 반환 개수, 점수 내림차순 |
| `nms_radius` / `nms_angle_degrees` | `0` / `30.0` | 중복 억제. 0이면 템플릿 대각선의 절반. 규칙은 gradient와 동일 |
| `position_nms` / `position_nms_radius` | `false` / `32` | 위치만 보는 추가 억제(각도 무시). gradient와 동일 |

내부 동작: 소스 엣지 추출 → 거리장 1회 계산 → 레벨마다 거리장 2×축소(min-pool) → 가장 저해상도에서
스트립·각도 스텝 스캔 → 후보를 원해상도까지 좁혀가며 ±위치/±각도 리파인 → 원해상도 전체 점으로 최종 점수
→ `minimum_score` 통과 → NMS → `max_matches` 상한.

### 입력과 결과

- 입력은 gradient와 같은 조건: 3×3 이상, 1·3·4채널(3·4채널은 앞 세 채널 평균).
- 템플릿은 윤곽(전경/배경 경계) 픽셀이 **최소 4개** 필요합니다. 적으면
  `std::invalid_argument` — `edge_threshold`를 낮추거나 윤곽이 또렷한 템플릿을 쓰세요.
- 엣지 추출은 전경(밝은 영역) 기준입니다 — 전경/배경이 명확한 템플릿을 등록하세요.
- `chamfer_match_result`는 `gradient_match_result`와 필드 구성이 같습니다
  (`found`, `x`, `y`, `angle_degrees`, `score`, 네 모서리).
- 회전된 템플릿 점들이 원본 영상 밖으로 나가면 그 후보는 점수 0입니다.

### gradient 매칭과의 차이

| | `gradient_matcher` | `chamfer_matcher` |
| --- | --- | --- |
| 대조 대상 | 방향별 그래디언트 값 | 엣지까지의 거리장 |
| 강점 | 텍스처·그래디언트가 살아있는 구조 | 조명 변화, 노이즈, 윤곽만 남는 장면 |
| 템플릿 | 그래디언트 히스토그램(무시영역 지원) | 엣지 점(무시영역 없음) |
| 템플릿 저장/불러오기 | `save`/`load` (`.vfm`) | 아직 없음 |
| 병렬 처리 | `parallel_threads` | 단일 스레드 |

`test_chamfer()`(네이티브)와 `TestChamfer()`(C#)가 위치·회전·빈 영상·예외 번역을 검증합니다.

## 테스트 이미지

`visionforge/test_images/`에 실제 산업 검사 영상이 들어 있습니다. 다중 검출,
실사진 노이즈, 회전 보정을 시험할 때 씁니다.

| 파일 | 출처 | 특징 |
| --- | --- | --- |
| `mvtec_loco_pushpins_*.png` (3장) | MVTec LOCO AD — `pushpins` | **물체 여러 개**(격자 배치, 각기 다른 회전각). 다중 검출 테스트용 |
| `mvtec_ad_pill_*.png` (3장) | MVTec AD — `pill` | 단일 알약, 검정 배경. 실사진 노이즈 테스트용 |
| `mvtec_ad_metal_nut_*.png` (2장) | MVTec AD — `metal_nut` | 단일 금속 너트 |

**출처:** MVTec Software GmbH —
[MVTec LOCO AD](https://www.mvtec.com/company/research/datasets/mvtec-loco-ad),
[MVTec AD](https://www.mvtec.com/company/research/datasets/mvtec-ad).
Hugging Face 미러(`Rafa612/mvtec_loco`, `foersben/mvtec-ad`)에서 `train/good`만 받아
파일명만 바꿨습니다(이미지 데이터는 무변경).

**라이선스:** CC BY-NC-SA 4.0 — 표시·비상업적·동일조건변경허락.
상업적 용도로는 쓸 수 없으며, 재배포 시 같은 조건이 적용됩니다.
상세는 `visionforge/test_images/README.md`에 있습니다.

실측(다중 검출, Release x64):
```
pushpins_000.png, 템플릿 @(710,363) 120×120
→ 25건 검출, score 0.8265~1.0000, 회전각 0/±90/±180/±85/±95°
→ 좌표가 8열 × 6행 격자에 정확히 대응
```
실사진은 합성보다 점수가 낮으므로 `minimum_score`(기본 0.7)를 0.55 정도로 낮추고,
`candidate_count`·`max_matches`는 물체 수만큼 키워야 합니다.

