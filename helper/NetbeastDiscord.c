// NetbeastDiscord.exe - the part of Netbeast that talks to Discord, with Discord's Social SDK (discord_partner_sdk.dll). A program of its own, so that trouble in there never reaches Netbeast.
// Netbeast starts it with its Application ID, writes one command per line to it, and reads one answer per line. Fields are separated by tabs. It ends when Netbeast does.
#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "cdiscord.h"
static Discord_Client client; static uint64_t app; static char* verifier; static const char* volatile step = "starting"; static CRITICAL_SECTION out, in; static char* queue[64]; static int count; static volatile LONG over;
static void Free(void* p) { (void)p; }
static void Say(const char* kind, const char* text, size_t n) { EnterCriticalSection(&out); fputs(kind, stdout); if (text) { fputc('\t', stdout); for (size_t i = 0; i < n; i++) fputc(text[i] == '\n' || text[i] == '\r' || text[i] == '\t' ? ' ' : text[i], stdout); } fputc('\n', stdout); fflush(stdout); LeaveCriticalSection(&out); }
static void Tell(const char* kind, const char* text) { Say(kind, text, text ? strlen(text) : 0); }
static char* Take(Discord_String s) { char* t = malloc(s.size + 1); if (s.size) memcpy(t, s.ptr, s.size); t[s.size] = 0; if (s.ptr) Discord_Free(s.ptr); return t; }
static Discord_String Str(const char* t) { Discord_String s = { (uint8_t*)t, strlen(t) }; return s; }
// FAILED <what> <Discord's kind of error> <web status> <its words>
static int Ok(Discord_ClientResult* r, const char* what) { int ok = Discord_ClientResult_Successful(r); if (!ok) { Discord_String s = { 0 }; Discord_ClientResult_ToString(r, &s); char* t = Take(s); char b[700]; snprintf(b, sizeof b, "%s %d %d %s", what, (int)Discord_ClientResult_Type(r), (int)Discord_ClientResult_Status(r), t); Tell("FAILED", b); free(t); } Discord_ClientResult_Drop(r); return ok; }
static LONG CALLBACK Crash(EXCEPTION_POINTERS* e) {
  char b[400], name[MAX_PATH] = "?"; HMODULE m = 0; void* at = e->ExceptionRecord->ExceptionAddress; GetModuleHandleExA(6, (LPCSTR)at, &m); if (m) GetModuleFileNameA(m, name, sizeof name); char* f = strrchr(name, '\\');
  snprintf(b, sizeof b, "%08lx in %s+%llx while %s", e->ExceptionRecord->ExceptionCode, f ? f + 1 : name, (unsigned long long)((char*)at - (char*)m), step); Tell("CRASH", b); TerminateProcess(GetCurrentProcess(), 77); return EXCEPTION_EXECUTE_HANDLER;
}
static void OnLog(Discord_String s, Discord_LoggingSeverity v, void* u) { (void)v; (void)u; char* t = Take(s); Tell("LOG", t); free(t); }
static void OnStatus(Discord_Client_Status s, Discord_Client_Error e, int32_t d, void* u) { (void)u; char b[80]; snprintf(b, sizeof b, "%d %d %d", (int)s, (int)e, (int)d); Tell("STATUS", b); }
static void OnUpdated(Discord_ClientResult* r, void* u) { (void)u; if (Ok(r, "USE")) { step = "connecting"; Discord_Client_Connect(&client); } }
static void OnToken(Discord_ClientResult* r, Discord_String access, Discord_String refresh, Discord_AuthorizationTokenType type, int32_t expires, Discord_String scopes, void* u) {
  (void)u; (void)type; char *a = Take(access), *f = Take(refresh); free(Take(scopes)); if (Ok(r, "TOKEN")) { size_t n = strlen(a) + strlen(f) + 40; char* b = malloc(n); snprintf(b, n, "%s %s %d", f, a, (int)expires); Tell("KEEP", b); free(b); step = "using the sign-in"; Discord_Client_UpdateToken(&client, Discord_AuthorizationTokenType_Bearer, Str(a), OnUpdated, Free, 0); } free(a); free(f);
}
static void OnCode(Discord_ClientResult* r, Discord_String code, Discord_String redirect, void* u) {
  (void)u; char *c = Take(code), *to = Take(redirect); if (Ok(r, "CODE")) { Tell("APPROVED", 0); step = "finishing the sign-in"; Discord_Client_GetToken(&client, app, Str(c), Str(verifier ? verifier : ""), Str(to), OnToken, Free, 0); } free(c); free(to);
}
static void OnShown(Discord_ClientResult* r, void* u) { (void)u; if (Ok(r, "SHOW")) Tell("SHOWN", 0); }
static void OnRevoked(Discord_ClientResult* r, void* u) { (void)u; if (Ok(r, "REVOKE")) Tell("REVOKED", 0); }
static void SignIn(void) {
  step = "asking to sign in"; Discord_AuthorizationCodeVerifier v = { 0 }; Discord_AuthorizationCodeChallenge ch = { 0 }; Discord_AuthorizationArgs a = { 0 }; Discord_String s = { 0 };
  Discord_Client_CreateAuthorizationCodeVerifier(&client, &v); Discord_AuthorizationCodeVerifier_Challenge(&v, &ch); Discord_AuthorizationCodeVerifier_Verifier(&v, &s); free(verifier); verifier = Take(s);
  Discord_AuthorizationArgs_Init(&a); Discord_AuthorizationArgs_SetClientId(&a, app); Discord_Client_GetDefaultPresenceScopes(&s); char* t = Take(s); Discord_AuthorizationArgs_SetScopes(&a, Str(t)); free(t); Discord_AuthorizationArgs_SetCodeChallenge(&a, &ch);
  Discord_Client_Authorize(&client, &a, OnCode, Free, 0); Discord_AuthorizationArgs_Drop(&a); Discord_AuthorizationCodeChallenge_Drop(&ch); Discord_AuthorizationCodeVerifier_Drop(&v); step = "waiting";
}
static void Play(char* name, char* details, char* since) {
  step = "showing a game"; Discord_Activity a = { 0 }; Discord_ActivityTimestamps t = { 0 }; Discord_Activity_Init(&a); Discord_Activity_SetName(&a, Str(name)); Discord_Activity_SetType(&a, Discord_ActivityTypes_Playing); if (details && *details) { Discord_String d = Str(details); Discord_Activity_SetDetails(&a, &d); }
  if (since && *since) { Discord_ActivityTimestamps_Init(&t); Discord_ActivityTimestamps_SetStart(&t, strtoull(since, 0, 10)); Discord_Activity_SetTimestamps(&a, &t); Discord_ActivityTimestamps_Drop(&t); } Discord_Client_UpdateRichPresence(&client, &a, OnShown, Free, 0); Discord_Activity_Drop(&a); step = "waiting";
}
static DWORD WINAPI Listen(void* p) { (void)p; static char b[16384]; while (fgets(b, sizeof b, stdin)) { b[strcspn(b, "\r\n")] = 0; EnterCriticalSection(&in); if (count < 64) queue[count++] = _strdup(b); LeaveCriticalSection(&in); } InterlockedExchange(&over, 1); return 0; }
static void Command(char* l) {
  char* f[4] = { l, 0, 0, 0 }; for (int i = 1; i < 4; i++) { char* t = strchr(f[i - 1], '\t'); if (!t) break; *t = 0; f[i] = t + 1; }
  if (!strcmp(f[0], "SIGNIN")) SignIn(); else if (!strcmp(f[0], "CODE") && f[1] && f[2] && f[3]) { step = "finishing the sign-in"; Discord_Client_GetToken(&client, app, Str(f[1]), Str(f[2]), Str(f[3]), OnToken, Free, 0); } else if (!strcmp(f[0], "TOKEN") && f[1]) { step = "renewing the sign-in"; Discord_Client_RefreshToken(&client, app, Str(f[1]), OnToken, Free, 0); } else if (!strcmp(f[0], "USE") && f[1]) { step = "using the sign-in"; Discord_Client_UpdateToken(&client, Discord_AuthorizationTokenType_Bearer, Str(f[1]), OnUpdated, Free, 0); } else if (!strcmp(f[0], "REVOKE") && f[1]) { step = "unlinking"; Discord_Client_RevokeToken(&client, app, Str(f[1]), OnRevoked, Free, 0); } else if (!strcmp(f[0], "PLAY") && f[1]) Play(f[1], f[2], f[3]); else if (!strcmp(f[0], "CLEAR")) Discord_Client_ClearRichPresence(&client); else if (!strcmp(f[0], "QUIT")) over = 1;
}
int main(int n, char** arg) {
  InitializeCriticalSection(&out); InitializeCriticalSection(&in); SetErrorMode(SEM_FAILCRITICALERRORS | SEM_NOGPFAULTERRORBOX); SetUnhandledExceptionFilter(Crash); app = n > 1 ? strtoull(arg[1], 0, 10) : 0; if (!app) { Tell("FAILED", "START 0 0 No Application ID"); return 2; }
  step = "starting Discord's SDK"; Tell("STEP", step); Discord_Client_Init(&client); step = "setting the Application ID"; Tell("STEP", step); Discord_Client_SetApplicationId(&client, app); step = "setting up"; Discord_Client_AddLogCallback(&client, OnLog, Free, 0, Discord_LoggingSeverity_Warning); Discord_Client_SetStatusChangedCallback(&client, OnStatus, Free, 0);
  Tell("READY", 0); step = "waiting"; CreateThread(0, 0, Listen, 0, 0, 0);
  while (!over) { char* l = 0; EnterCriticalSection(&in); if (count) { l = queue[0]; memmove(queue, queue + 1, --count * sizeof *queue); } LeaveCriticalSection(&in); if (l) { Command(l); free(l); } Discord_RunCallbacks(); Sleep(15); }
  step = "closing"; Discord_Client_ClearRichPresence(&client); for (int i = 0; i < 15; i++) { Discord_RunCallbacks(); Sleep(20); } Discord_Client_Disconnect(&client); for (int i = 0; i < 10; i++) { Discord_RunCallbacks(); Sleep(20); } Tell("BYE", 0); ExitProcess(0);
}
