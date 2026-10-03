# Database Core

# English | [Tiếng Việt](README_VI.md)

## Introduction
- Developed alongside with [Community Script Hook V .NET Core](https://github.com/Nozomu-san/CommunityScriptHookVDotNetCore), DatabaseCore is Json-based design to organize data.
- No unsafe builds guaranteed.

## Role
- On 6-infrastructure one-way model: *Host - Central Brain - Extended Contents - Dynamic Library - Inherited Class - Human Readables*, 2 projects are both from *Dynamic Library* infrastructure.

## Components

### StandardDataPipeline (Database Pipeline Resolver)
- Asynchronous database handle: This is important on sandbox game such as GTA V.

### StandardJsonConfiguration (Json Configuration Handler)
- There are 3 types of database when using with *Inherited Class*, such as configs, addons and hybrid between both. One is simply configurate how mod operate, one is addons for mod to operate based on known formula, ad one is for combination from both, where 1 formula is not enough.

## Requirements

### As End-user
- [Community Script Hook V .NET Core](https://github.com/Nozomu-san/CommunityScriptHookVDotNetCore).
- [.NET Core Runtime](https://dotnet.microsoft.com/en-us/download/dotnet).
- [.NET Host](https://www.nuget.org/packages/Microsoft.NETCore.App.Host.win-x64).

### As Co-Developers (Recommended since I am busy all the time)
- [Visual Studio 2026](https://visualstudio.microsoft.com) or [Visual Studio Insiders](https://visualstudio.microsoft.com/insiders).
- [.NET Core SDK](https://dotnet.microsoft.com/en-us/download/dotnet) (only requires on Previews, for Release is already part of Visual Studio Installer).