# 천추 HD-2D 소품 제작

Blender에서 3D 소품을 정사영으로 렌더링해 Godot 클라이언트의 640×360 도트 화면에 쓸 투명 PNG를 만든다. 64×64는 소품 한 장의 기본 크기다. 카메라에 여백을 남기고 스튜디오 조명과 캐비티 음영으로 형태를 살린다. 캐릭터와 이펙트에는 기존 제작 도구를 사용한다.

## Windows에서 변환

저장소 루트에서 Blender 실행 파일 경로를 지정한다. 입력에 .glb 또는 .gltf 한 개나 폴더를 지정할 수 있다. .gltf에 연결된 텍스처와 .bin은 원본 상대 경로에 둔다.

```powershell
$blender = 'C:/Program Files/Blender Foundation/Blender 5.3/blender.exe'
& $blender -b --factory-startup --python-exit-code 1 -P tools/hd2d/render.py -- --input C:/art/cc0/rock --output client/assets/hd2d/props --size 64 --yaw 35 --write-metadata
```

폴더를 입력하면 하위 폴더 구조를 유지한다. 같은 경로의 결과를 다시 생성하면 덮어쓴다. 출력 이름은 원본 파일명에 .png를 붙인 형태다. Godot의 Sprite2D 또는 상위 CanvasItem에서 Texture Filter를 Nearest로 설정하고 화면에서 정수 배율을 유지한다. 카메라가 각 모델의 크기에 맞춰 구도를 잡으므로 게임 안의 상대 크기는 배치할 때 지정한다.

## 지면 기준점

`--write-metadata`는 PNG 옆에 `.png.json`을 생성한다. `ground_anchor_px`는 이미지 좌상단에서 잰 픽셀 좌표다. 모델의 최하부 정점들을 기준으로 산출하므로 투명 여백이 달라도 배치 원점을 맞출 수 있다. 중앙 정렬한 Sprite2D의 `offset`은 `texture_size / 2 - ground_anchor_px`다. Sprite3D는 로컬 Y축이 위를 향하므로 그 결과의 Y 부호를 바꾼다. `pixels_per_blender_unit`의 역수를 Sprite3D의 `pixel_size`로 쓰면 원본 Blender 단위를 유지한다. 카메라 각도를 바꾸면 새 PNG와 기준점을 함께 생성한다.

메타데이터에는 카메라 방위각, Blender 버전, 입력 모델 및 외부 glTF 버퍼·텍스처의 SHA-256을 기록한다. 원본 출처와 라이선스는 별도로 기록한다.

## CC0 원본

- Poly Haven의 [Rock 01](https://polyhaven.com/a/rock_01) 1K glTF. [CC0 라이선스](https://polyhaven.com/license).
- Kenney의 [Nature Kit](https://kenney.nl/assets/nature-kit). CC0 나무, 풀, 바위 소품 후보.

새 에셋을 채택할 때 출처 URL과 라이선스를 함께 기록한다. 변환은 Blender에서 로컬로 실행되며 MCP 연결이나 유료 생성 서비스가 필요 없다.

## 전장·마을 자연물 메시

Kay Lousberg의 [Medieval Hexagon Pack 1.0](https://github.com/KayKit-Game-Assets/KayKit-Medieval-Hexagon-Pack-1.0)에서 바위, 그루터기, 수변 식물과 수련잎을 가져왔다. 원본 커밋과 입력·출력 SHA-256은 `asset_manifest.json`에 기록했다. 원본 OBJ와 해당 커밋의 `LICENSE.txt`로 해시를 대조한 뒤 아래 명령으로 다시 만들 수 있다.

```powershell
python tools/hd2d/prepare_kaykit_rocks.py C:/art/kaykit/addons/kaykit_medieval_hexagon_pack/Assets/obj/decoration/nature client/assets/hd2d/props
```

변환기는 소품의 바닥을 Y=0에 맞추고 가로·세로·깊이를 각각 1로 정규화한다. 렌더러는 배치에 맞게 실제 크기를 조정한다. 전장과 산길은 무광 석재를 쓰고, 마을 연못은 문화별 물빛과 식물 색을 사용한다. 구릉과 초원은 같은 두 능선 모델에 서로 다른 높이와 색을 적용한다.

같은 팩의 시장 짐 상자, 열린 진열 상자, 나무통도 변환하려면 위 명령에 `--market-source C:/art/kaykit/addons/kaykit_medieval_hexagon_pack/Assets/obj/decoration/props`를 덧붙인다.
