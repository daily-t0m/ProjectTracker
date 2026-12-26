PROJECT TRACKER

A small Windows app that shows every project you have running: how far along it is, whether it needs you, and about when it will finish. It never uses Claude, so it costs none of your usage limit.


WHAT'S IN THIS ZIP

- ProjectTracker-Setup.exe   the installer
- PROMPT-CHAT.txt            text to paste into a Claude chat, so your chats report their progress
- README.txt                 this file


INSTALL

1. Extract the zip: right-click it and choose Extract All.
2. Open ProjectTracker-Setup.exe. It installs for you only and doesn't need administrator rights.
3. The app opens when it's done. It's also in your Start menu.


IF WINDOWS SAYS "UNKNOWN PUBLISHER" OR "WINDOWS PROTECTED YOUR PC"

This shows because the app isn't signed with a paid certificate. If you got the zip from
https://github.com/daily-t0m/ProjectTracker/releases
click More info, then Run anyway. If you got it anywhere else, don't run it.


FIRST SETUP

1. Pick your project folder. C:\ProjectTracker is already filled in. If you pick another one, change it in PROMPT-CHAT.txt too.
2. Leave the GitHub boxes empty unless you need them. The app works fully with just the folder.
3. Click Start. The list is empty until something is running.
4. Open PROMPT-CHAT.txt, paste all of it into a new Claude chat, and pin that chat. It writes prompts for your other chats that tell them to report their progress. It also has your project folder made.

Claude Code sessions, Blender renders and changing project folders show up by themselves.

GitHub is only for chats that can't save to your PC. It needs a repo of your own and a read-only key, which Windows keeps in Credential Manager. You can change all of this later in Settings.


CLAUDE USAGE, OPTIONAL

The app can show how much of your Claude 5-hour and weekly limits is used, next to the clock. It counts everything on your account: the website, the apps and Claude Code. You need Claude Code and a Pro, Max or Ultra plan.

1. In the app, open Settings and click Copy PowerShell command under Claude usage.
2. Open PowerShell from the Start menu, in the Windows account where you use Claude Code.
3. Paste the command and press Enter. It should end with DONE. If it says STOPPED, it tells you why.
4. The numbers appear after Claude Code's next reply, and refresh each time it replies. If you haven't used Claude Code for a while, the app shows how old they are.

To remove it, take the "statusLine" line out of settings.json in your user folder's .claude folder.


PHONE WIDGET, OPTIONAL

The app can send your running jobs to a small private page of your own, for a widget on your phone. It is off unless you turn it on. The page is free on Cloudflare, and the steps are here:
https://github.com/daily-t0m/ProjectTracker/tree/main/phone


UPDATES

The app checks for a new version once a day and shows an Update now button. You don't need a key, a GitHub account or this zip again. Your settings and history are kept. If a new version can't start, the one you had is put back.


REMOVE IT

Uninstall Project Tracker in Windows Settings, under Apps. Your project folder is left alone.
