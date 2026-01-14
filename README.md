# DayflowSharp (C# WPF)
**THANKS FOR IDEAS FROM [DAYFLOW](https://github.com/JerryZLiu/Dayflow) & [DAYFLOW_FOR_WINDOWS](https://github.com/zhanyutx/Dayflow_for_windows)**

DayflowSharp is a C# WPF application which analyzes your destop working activities and generates activity and daily summaries automatically.
It takes screenshots and sends images to LLM. Then it generates daily summaries based on the analysis results from LLM and stores them in a local database(Sqlite). 
All the pictures will be stored and processed **locally** if you have a local LLM setup (e.g., Ollama).

## Prerequisites
- .NET 8 SDK
- Windows 10/11
- Ollama (for local LLMs) or access to remote LLMs
- A compatible LLM model with vision support (e.g., qwen3-vl, etc.)

## Quick start

1. Install .NET 8 SDK.
2. Build and run:

```
cd csharp/DayflowSharp
dotnet restore
dotnet run
```

## Notes
- I tested it locally on Windows 11 with Ollama installed. Remote LLMs should also work(but i cannot test it).
- Some LLMs may not support image input or only support single image input, please make sure your LLM supports it.
- some LLMs(especially with tiny parameters) may perform poor on activity analysis, please choose a larger model if needed.
- There are still some bugs, feel free to open issues or PRs.
- The project runs analysis frequently. Please pay attention to your token consumption if you use online LLM service.

## License
This project is licensed under the MIT License.