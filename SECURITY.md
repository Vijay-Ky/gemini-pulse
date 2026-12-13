# Security Policy

## Local Antigravity Integration
Gemini Pulse communicates **exclusively** with the local Antigravity Language Server (`127.0.0.1`) discovered from active `language_server` processes and `%USERPROFILE%\.gemini\antigravity\daemon\hub_*.json`.

- **No External Telemetry**: Quota data and local usage history are never transmitted to any external server.
- **No Credential Persistence**: Session CSRF tokens are held in memory only and are never logged or written to disk.
- **Scoped TLS Validation**: Loopback certificate validation is scoped strictly to `127.0.0.1` / `localhost`.

## Reporting a Vulnerability
If you discover a security issue, please open a private security advisory on GitHub rather than posting exploit details in a public issue.
