@echo off
chcp 65001 >nul
cd /d "%~dp0"
echo.
echo  === 테트리니아 프로젝트를 깃허브(imonefe/Hope_mk.2)에 올립니다 ===
echo.

where git >nul 2>nul
if errorlevel 1 goto nogit

git config user.name >nul 2>nul
if errorlevel 1 goto askname
goto nameok
:askname
set /p GN=깃허브 아이디를 입력하고 엔터: 
git config --global user.name "%GN%"
set /p GE=깃허브 이메일을 입력하고 엔터: 
git config --global user.email "%GE%"
:nameok

if exist ".git" goto upload

echo [준비] 깃허브에 이미 올라가 있는 내용과 이 폴더를 연결합니다...
git init -b main
git remote add origin https://github.com/imonefe/Hope_mk.2.git
git fetch origin
if errorlevel 1 goto failed
rem 저장소의 기록 위에 이 폴더의 지금 파일을 그대로 얹는다 (이 폴더의 파일은 건드리지 않는다)
git reset origin/main
git checkout origin/main -- .gitignore README.md 2>nul

:upload
echo.
echo [1/3] 바뀐 파일을 담는 중...
git add .
echo [2/3] 저장하는 중...
git commit -m "Update %date% %time%"
echo [3/3] 깃허브로 올리는 중... (로그인 창이 뜨면 로그인하세요)
git push -u origin main
if errorlevel 1 goto retry
goto done

:retry
echo.
echo 그사이 다른 사람이 올린 내용을 받아서 합친 뒤 다시 올립니다...
git pull origin main --no-rebase --no-edit
if errorlevel 1 goto failed
git push -u origin main
if errorlevel 1 goto failed

:done
echo.
echo  === 끝났습니다. 깃허브 저장소 페이지를 새로고침해 보세요. ===
echo.
pause
exit /b 0

:failed
echo.
echo  올리지 못했습니다. 위에 나온 메시지를 복사해서 Claude에게 보여 주세요.
echo.
pause
exit /b 1

:nogit
echo  git이 설치되어 있지 않습니다.
echo  PowerShell에서  winget install Git.Git  을 실행한 뒤 이 파일을 다시 실행하세요.
echo.
pause
exit /b 1
