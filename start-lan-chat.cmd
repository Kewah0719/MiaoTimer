@echo off
cd /d "%~dp0"
python -c "import cryptography" 2>nul || python -m pip install --only-binary=:all: cryptography
python "Server\lan_chat.py" %*
pause
