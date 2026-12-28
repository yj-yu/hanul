# 천추 오프라인 저장 가져오기 · Import an offline Cheonchu save

170회까지의 오프라인 개발판에서 만든 원본 `.hsav`에만 한 번 사용하세요.
`main`, `gateward-145`, 이미 변환한 저장에는 사용하지 마세요.
파일만으로는 출처를 구분할 수 없으며 잘못 변환하면 군령장과 신앙 기록이 바뀝니다.
저장소 루트에서 실행하세요. 원본은 그대로 두고 새 파일만 만듭니다.

Run once from the repository root on a known original `.hsav` from the offline builds through round 170.
Keep `main`, `gateward-145` and previously converted saves out of this tool.
The file cannot identify its source, so a mistaken conversion can change pledge and faith records.
The command creates a new file and refuses to overwrite an existing one.

```sh
dotnet run --project tools/Hanul.ImportCheonchu -- --offline-170 original.hsav new.hsav
```
