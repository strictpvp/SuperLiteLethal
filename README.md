# SuperLiteLethal

리썰 컴퍼니의 렉을 줄이는 클라이언트 전용 BepInEx 5 모드입니다. 화질은 낮추지 않습니다.

## 설치

`SuperLiteLethal-버전.dll`을 `BepInEx/plugins`에 넣습니다. 예전 버전의 DLL은 먼저 지웁니다.
설정은 게임을 한 번 실행하면 생기는 `BepInEx/config/me.strictpvp.superlitelethal.cfg`에서 바꿉니다.

## 빌드

```
dotnet build -c Release -p:BepInExCore=<BepInEx/core 경로> -o out
```

게임이 설치된 폴더를 쓰려면 `-p:Managed=<Lethal Company_Data/Managed 경로>`를 붙입니다. 없으면 NuGet의 `LethalCompany.GameLibs.Steam`으로 빌드합니다.

푸시할 때마다 GitHub Actions가 빌드한 DLL을 Artifacts에 올립니다. `v0.14.0`처럼 버전과 같은 태그를 푸시하면 릴리스도 만듭니다.
