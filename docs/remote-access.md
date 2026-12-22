# Running PianoMapper Remotely (archie via laptop)

## Browser app: local input and audio on the laptop

The browser build downloads WebAssembly and static assets from `archie`, then handles MIDI input/output, command shortcuts, rendering, and Web Audio on the laptop. The USB piano must therefore be connected to the laptop running the browser, not to `archie`. You do not need VNC or an audio stream for this path; selecting **MIDI piano** sends generated notes directly to the piano attached to the laptop.

Start the development host on `archie` from the repository root:

```bash
dotnet run --project PianoMapper.Web/PianoMapper.Web.csproj --urls http://127.0.0.1:5080
```

Forward it from the laptop:

```bash
ssh -f -N -L 5080:localhost:5080 mirusser@192.168.0.74
```

Open `http://localhost:5080`. Browsers treat localhost as a secure context for Web MIDI and service workers. Select **Connect MIDI piano** and allow MIDI access when prompted; in Firefox, select **Remember this decision** for automatic reconnection on later visits. For regular shared access, publish the PWA and place `wwwroot` behind an HTTPS static host instead of leaving the development server running.
