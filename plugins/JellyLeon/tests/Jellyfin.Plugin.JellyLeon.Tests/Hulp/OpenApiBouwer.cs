using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.JellyLeon.Core.Errors;
using Jellyfin.Plugin.JellyLeon.Core.Http;

namespace Jellyfin.Plugin.JellyLeon.Tests.Hulp;

/// <summary>
/// Bouwt docs/openapi/jelly-leon-plugin.openapi.json uit de routetabel en de schema's hieronder (contract §5). De
/// drifttest vergelijkt het resultaat met het bestand in de repo; de schematest houdt echte antwoorden ertegen.
/// </summary>
internal static partial class OpenApiBouwer
{
    private const string Vast = """
    {
      "openapi": "3.0.3",
      "info": {
        "title": "Jelly Leon-plugin (Jellyfin.Plugin.JellyLeon)",
        "version": "0.2.0",
        "description": "Fork-eigen routes van de ene Jelly Leon-plugin (ADR-0016). Draait binnen de Jellyfin-server (zelfde poort). /connector/v1/** is alleen voor de Hub (gepinde sleutelset, contract 1.3 §4 en §6); /media/v1/** gebruikt de gewone serveraanmelding. Dit bestand wordt gegenereerd uit de routetabel van de plugin; de upstream-API staat ongewijzigd in jelly-leon.openapi.json. Zoeken en scènes (B03-008) zoeken in P4 alleen in de tekst van bestaande ondertitelsporen."
      },
      "paths": {
        "/media/v1/version": {
          "get": {
            "operationId": "JellyLeonGetVersion",
            "summary": "Forkversie, upstream-basis en compatibiliteit plugin ↔ server",
            "security": [{ "CustomAuthentication": [] }],
            "responses": {
              "200": {
                "description": "Versie-informatie; status is compatibel, afwijkend of unknown (nooit gesimuleerd groen).",
                "content": { "application/json": { "schema": { "$ref": "#/components/schemas/ForkVersionInfo" } } }
              },
              "401": { "description": "Niet aangemeld (geen geldige Jellyfin-sessie of API-sleutel)." }
            }
          }
        }
      },
      "components": {
        "securitySchemes": {
          "CustomAuthentication": {
            "type": "apiKey",
            "in": "header",
            "name": "Authorization",
            "description": "Jellyfin-authenticatie: Authorization: MediaBrowser Token=\"<token>\" (sessie of API-sleutel). Beheerroutes vragen een beheerder; een kinderprofiel krijgt 403."
          },
          "HubJwt": {
            "type": "http",
            "scheme": "bearer",
            "bearerFormat": "JWT",
            "description": "Hub-JWT (EdDSA, aud jelly-leon) ondertekend met de gepinde sleutelset: gebruikers-JWT of dienst-JWT. Zonder pin 401 not_linked; rol kind 403."
          }
        },
        "schemas": {
          "ForkVersionInfo": {
            "type": "object",
            "required": ["schema_version", "fork_version", "upstream_tag", "upstream_commit", "plugin_built_against", "plugin_version", "server_version", "server_product_name", "display_name", "status", "reason_code", "message", "observed_at"],
            "properties": {
              "schema_version": { "type": "string", "example": "1.0" },
              "fork_version": { "type": "string", "description": "<upstream>-jl.<N> (ADR-0005)", "example": "10.11.11-jl.0" },
              "upstream_tag": { "type": "string", "example": "v10.11.11" },
              "upstream_commit": { "type": "string" },
              "plugin_built_against": { "type": "string", "description": "Jellyfin-versie waartegen de plugin is gebouwd" },
              "plugin_version": { "type": "string" },
              "server_version": { "type": "string", "description": "Versie die de server aan clients meldt (technische identiteit)" },
              "server_product_name": { "type": "string", "description": "Hoort 'Jellyfin Server' te zijn (ADR-0003)" },
              "display_name": { "type": "string", "example": "Jelly Leon" },
              "status": { "type": "string", "enum": ["compatibel", "afwijkend", "unknown"] },
              "reason_code": { "type": "string", "enum": ["ok", "plugin_abi_mismatch", "technical_identity_changed", "version_unknown"] },
              "message": { "type": "string", "description": "Nederlandse uitleg" },
              "observed_at": { "type": "string", "format": "date-time" }
            }
          }
        }
      }
    }
    """;

    private const string Schemas = """
    {
      "Fout": {
        "type": "object", "additionalProperties": false, "required": ["code", "message", "details", "trace_id"],
        "properties": {
          "code": { "type": "string", "enum": [] },
          "message": { "type": "string", "description": "Nederlandse uitleg" },
          "details": { "type": "object" },
          "trace_id": { "type": "string", "format": "uuid" }
        }
      },
      "WatchCapabilities": {
        "type": "object", "additionalProperties": false,
        "required": ["schema_version", "plugin_version", "jellyfin_version", "decorator_active", "health", "observed_at", "features", "limits"],
        "properties": {
          "schema_version": {"type": "string", "enum": ["1.0"]},
          "plugin_version": {"type": "string"},
          "jellyfin_version": {"type": "string"},
          "decorator_active": {"type": "boolean"},
          "health": {"type": "string", "enum": ["healthy", "degraded", "down"]},
          "observed_at": {"type": "string", "format": "date-time"},
          "features": {"type": "object", "additionalProperties": false, "required": ["privacy", "invites", "laggard_policy", "follow_mode", "telemetry", "sync_seed", "chat", "reactions", "external", "admission"], "properties": {"privacy": {"type": "boolean"}, "invites": {"type": "boolean"}, "laggard_policy": {"type": "string", "enum": ["plugin", "uit"]}, "follow_mode": {"type": "boolean"}, "telemetry": {"type": "boolean"}, "sync_seed": {"type": "boolean"}, "chat": {"type": "boolean"}, "reactions": {"type": "boolean"}, "external": {"type": "string", "enum": ["uit"]}, "admission": {"type": "string", "enum": ["waarschuwen", "blokkeren"]}}},
          "limits": {"type": "object", "additionalProperties": false, "required": ["max_participants"], "properties": {"max_participants": {"type": "integer", "minimum": 2, "maximum": 20}}}
        }
      },
      "WatchGroepen": {
        "type": "object", "additionalProperties": false,
        "required": ["items", "next_cursor"],
        "properties": {
          "items": {"type": "array", "items": {"type": "object", "additionalProperties": false, "required": ["group_id", "name", "state", "visibility", "is_owner", "etag", "is_member", "invited", "participants_count", "followers_count", "sync_quality"], "properties": {"group_id": {"type": "string", "format": "uuid"}, "name": {"type": "string"}, "state": {"type": "string"}, "visibility": {"type": "string", "enum": ["open", "huishouden", "prive"]}, "is_owner": {"type": "boolean"}, "etag": {"type": "string"}, "is_member": {"type": "boolean"}, "invited": {"type": "boolean"}, "participants_count": {"type": "integer", "minimum": 0}, "followers_count": {"type": "integer", "minimum": 0}, "sync_quality": {"type": "object", "nullable": true}}}},
          "next_cursor": {"type": "string", "format": "uuid", "nullable": true}
        }
      },
      "WatchDiagnose": {
        "type": "object", "additionalProperties": false,
        "required": ["group_id", "observed_at", "participants", "followers"],
        "properties": {
          "group_id": {"type": "string", "format": "uuid"},
          "observed_at": {"type": "string", "format": "date-time"},
          "participants": {"type": "array", "items": {"type": "object", "additionalProperties": false, "required": ["participant_id", "display_name", "is_self", "network", "ping_ms", "drift_ms", "state", "play_method", "transcode_reasons", "hw_accel", "lane"], "properties": {"participant_id": {"type": "string", "pattern": "^[0-9a-f]{16}$", "nullable": true, "description": "Voor E8; null als Jelly Leon de sessie niet kent"}, "display_name": {"type": "string"}, "is_self": {"type": "boolean"}, "network": {"type": "string"}, "ping_ms": {"type": "integer", "minimum": 0, "nullable": true}, "drift_ms": {"type": "object", "nullable": true}, "state": {"type": "string"}, "play_method": {"type": "string"}, "transcode_reasons": {"type": "array", "items": {"type": "string"}}, "hw_accel": {"type": "string"}, "lane": {"type": "string"}}}},
          "followers": {"type": "array", "items": {"type": "object", "additionalProperties": false, "required": ["participant_id", "display_name", "is_self", "label", "status"], "properties": {"participant_id": {"type": "string", "pattern": "^[0-9a-f]{16}$"}, "display_name": {"type": "string", "nullable": true}, "is_self": {"type": "boolean"}, "label": {"type": "string", "enum": ["Volgen (\u00b12 s)"]}, "status": {"type": "string", "enum": ["actief", "gestopt", "niet_synchroon"]}}}, "description": "Volgmodus (B03-026): sessies zonder SyncPlay die de groep spiegelen"}
        }
      },
      "WatchToelating": {
        "type": "object", "additionalProperties": false,
        "required": ["group_id", "observed_at", "participants", "prediction", "capacity", "advice_nl", "mode", "blocked"],
        "properties": {
          "group_id": {"type": "string", "format": "uuid"},
          "observed_at": {"type": "string", "format": "date-time"},
          "participants": {"type": "integer", "minimum": 0},
          "prediction": {"type": "object", "additionalProperties": false, "required": ["direct_play", "transcode", "unknown"], "properties": {"direct_play": {"type": "integer", "minimum": 0}, "transcode": {"type": "integer", "minimum": 0}, "unknown": {"type": "integer", "minimum": 0}}},
          "capacity": {"type": "object", "additionalProperties": false, "required": ["free_live_slots", "source", "status"], "properties": {"free_live_slots": {"type": "integer", "minimum": 0, "nullable": true}, "source": {"type": "string", "enum": ["planner"]}, "status": {"type": "string", "enum": ["ok", "krap", "vol", "onbekend"]}}},
          "advice_nl": {"type": "string"},
          "mode": {"type": "string", "enum": ["waarschuwen", "blokkeren"]},
          "blocked": {"type": "boolean", "description": "Alleen true bij mode blokkeren en status vol; geldt alleen voor een groepstart vanuit Jelly Leon-web, nooit voor Join of een stock-client"}
        }
      },
      "WatchVolgbaar": {
        "type": "object", "additionalProperties": false,
        "required": ["items"],
        "properties": {
          "items": {"type": "array", "items": {"type": "object", "additionalProperties": false, "required": ["session_id", "device_name", "client", "following_group_id"], "properties": {"session_id": {"type": "string"}, "device_name": {"type": "string", "nullable": true}, "client": {"type": "string", "nullable": true}, "following_group_id": {"type": "string", "format": "uuid", "nullable": true}}}}
        }
      },
      "WatchVolgerVerzoek": {
        "type": "object", "additionalProperties": false,
        "required": ["session_id"],
        "properties": {"session_id": {"type": "string", "maxLength": 64, "description": "Een eigen sessie met mediabesturing die niet zelf in een groep zit"}}
      },
      "WatchVolger": {
        "type": "object", "additionalProperties": false,
        "required": ["group_id", "session_id", "status", "label"],
        "properties": {
          "group_id": {"type": "string", "format": "uuid"},
          "session_id": {"type": "string"},
          "status": {"type": "string", "enum": ["actief", "gestopt", "niet_synchroon"]},
          "label": {"type": "string", "enum": ["Volgen (\u00b12 s)"]}
        }
      },
      "WatchMeta": {
        "type": "object", "additionalProperties": false,
        "required": ["group_id", "visibility", "laggard_policy", "laggard_grace_seconds", "is_owner", "etag"],
        "properties": {
          "group_id": {"type": "string", "format": "uuid"},
          "visibility": {"type": "string", "enum": ["open", "huishouden", "prive"]},
          "laggard_policy": {"type": "string", "enum": ["wachten", "doorgaan_na_wachttijd"]},
          "laggard_grace_seconds": {"type": "integer", "minimum": 3, "maximum": 25},
          "is_owner": {"type": "boolean"},
          "etag": {"type": "string"}
        }
      },
      "WatchMetaVerzoek": {
        "type": "object", "additionalProperties": false,
        "required": ["visibility"],
        "properties": {
          "visibility": {"type": "string", "enum": ["open", "huishouden", "prive"], "description": "open is niet toegestaan met een kind in de groep"},
          "laggard_policy": {"type": "string", "enum": ["wachten", "doorgaan_na_wachttijd"], "description": "doorgaan_na_wachttijd = route 1 (B03-025): na laggard_grace_seconds hervat de plugin de groep zoals upstream na 30 s; weglaten = huidige waarde"},
          "laggard_grace_seconds": {"type": "integer", "minimum": 3, "maximum": 25, "description": "Weglaten = huidige waarde"}
        }
      },
      "WatchUitnodigVerzoek": {
        "type": "object", "additionalProperties": false,
        "required": ["user_ids"],
        "properties": {
          "user_ids": {"type": "array", "minItems": 1, "maxItems": 20, "items": {"type": "string", "format": "uuid"}},
          "expires_in_minutes": {"type": "integer", "minimum": 5, "maximum": 1440, "default": 120},
          "notify": {"type": "boolean", "default": true}
        }
      },
      "WatchUitnodigingen": {
        "type": "object", "additionalProperties": false,
        "required": ["invites", "skipped"],
        "properties": {
          "invites": {"type": "array", "items": {"type": "object", "additionalProperties": false, "required": ["invite_id", "group_id", "user_id", "status", "expires_at", "notified_sessions"], "properties": {"invite_id": {"type": "string", "format": "uuid"}, "group_id": {"type": "string", "format": "uuid"}, "user_id": {"type": "string", "format": "uuid"}, "status": {"type": "string", "enum": ["open"]}, "expires_at": {"type": "string", "format": "date-time"}, "notified_sessions": {"type": "integer", "minimum": 0, "description": "0 bij een al openstaande uitnodiging (hooguit één melding per uitnodiging)"}}}},
          "skipped": {"type": "array", "items": {"type": "object", "additionalProperties": false, "required": ["user_id", "reason"], "properties": {"user_id": {"type": "string", "format": "uuid"}, "reason": {"type": "string", "enum": ["niet_uitnodigbaar"], "description": "Bewust één reden: geen orakel"}}}}
        }
      },
      "WatchUitnodigingStatus": {
        "type": "object", "additionalProperties": false,
        "required": ["invite_id", "status"],
        "properties": {
          "invite_id": {"type": "string", "format": "uuid"},
          "status": {"type": "string", "enum": ["afgewezen", "ingetrokken"]}
        }
      },
      "WatchUitnodigingLijst": {
        "type": "object", "additionalProperties": false,
        "required": ["items"],
        "properties": {
          "items": {"type": "array", "items": {"type": "object", "additionalProperties": false, "required": ["invite_id", "group_id", "group_name", "from", "expires_at", "status"], "properties": {"invite_id": {"type": "string", "format": "uuid"}, "group_id": {"type": "string", "format": "uuid"}, "group_name": {"type": "string", "nullable": true, "description": "Alleen bij een openstaande uitnodiging"}, "from": {"type": "object", "additionalProperties": false, "required": ["display_name"], "properties": {"display_name": {"type": "string", "nullable": true}}}, "expires_at": {"type": "string", "format": "date-time"}, "status": {"type": "string", "enum": ["open", "geaccepteerd", "afgewezen", "verlopen", "ingetrokken"]}}}}
        }
      },
      "WatchDeelnemerVerwijderd": {
        "type": "object", "additionalProperties": false,
        "required": ["participant_id", "status"],
        "properties": {
          "participant_id": {"type": "string", "pattern": "^[0-9a-f]{16}$"},
          "status": {"type": "string", "enum": ["verwijderd"]}
        }
      },
      "WatchRechtencontrole": {
        "type": "object", "additionalProperties": false,
        "required": ["generated_at", "server", "selftest", "external_mode", "tailscale_acl_precondition", "decorator", "users", "mediaguard"],
        "properties": {
          "generated_at": {"type": "string", "format": "date-time"},
          "server": {"type": "object", "additionalProperties": false, "required": ["enable_remote_access", "remote_ip_filter", "local_network_subnets_contains_vpn", "observed_source_ip_class"], "properties": {"enable_remote_access": {"type": "boolean", "nullable": true}, "remote_ip_filter": {"type": "string", "enum": ["leeg", "allowlist", "blocklist", "onbekend"]}, "local_network_subnets_contains_vpn": {"type": "boolean", "nullable": true}, "observed_source_ip_class": {"type": "string", "enum": ["lan", "vpn", "extern", "docker_gateway", "onbekend"]}}},
          "selftest": {"type": "object", "additionalProperties": false, "required": ["anonymous_stream_routes", "checked_at"], "properties": {"anonymous_stream_routes": {"type": "string", "enum": ["open", "gesloten", "onbekend"]}, "checked_at": {"type": "string", "format": "date-time", "nullable": true}}},
          "external_mode": {"type": "string", "enum": ["uit", "vpn_huishouden", "vpn_gasten"]},
          "tailscale_acl_precondition": {"type": "object", "additionalProperties": false, "required": ["status", "confirmed_by_admin"], "properties": {"status": {"type": "string", "enum": ["niet_te_verifieren"]}, "confirmed_by_admin": {"type": "boolean"}}},
          "decorator": {"type": "object", "additionalProperties": false, "required": ["active", "health"], "properties": {"active": {"type": "boolean"}, "health": {"type": "string", "enum": ["healthy", "degraded", "down"]}}},
          "users": {"type": "array", "items": {"type": "object", "additionalProperties": false, "required": ["user_id", "display_name", "syncplay_access", "is_kid", "is_guest", "remote_access", "remote_bitrate_limit_kbps", "findings"], "properties": {"user_id": {"type": "string", "format": "uuid"}, "display_name": {"type": "string"}, "syncplay_access": {"type": "string", "enum": ["CreateAndJoinGroups", "JoinGroups", "None"]}, "is_kid": {"type": "boolean"}, "is_guest": {"type": "boolean"}, "remote_access": {"type": "boolean"}, "remote_bitrate_limit_kbps": {"type": "integer", "minimum": 1, "nullable": true}, "findings": {"type": "array", "items": {"type": "object", "additionalProperties": false, "required": ["code", "severity", "advies_nl"], "properties": {"code": {"type": "string", "enum": ["kid_can_create_groups", "guest_remote_without_bitrate_limit", "privacy_inactive_set_syncplay_none"]}, "severity": {"type": "string", "enum": ["info", "waarschuwing", "kritiek"]}, "advies_nl": {"type": "string"}}}}}}},
          "mediaguard": {"type": "object", "additionalProperties": false, "required": ["status", "hold_active", "observed_at"], "properties": {"status": {"type": "string", "enum": ["gekoppeld_aan_deze_server", "ander_doel", "niet_bereikbaar", "niet_ingesteld", "onbekend"]}, "hold_active": {"type": "boolean", "nullable": true}, "observed_at": {"type": "string", "format": "date-time", "nullable": true}}}
        }
      },
      "WatchOverzicht": {
        "type": "object", "additionalProperties": false,
        "required": ["observed_at", "active_groups", "participants", "followers", "vpn_participants", "external_participants", "transcoding_participants", "p95_drift_ms_24h", "laggard_events_24h", "decorator_active", "decorator_status"],
        "properties": {
          "observed_at": {"type": "string", "format": "date-time"},
          "active_groups": {"type": "integer", "minimum": 0}, "participants": {"type": "integer", "minimum": 0}, "followers": {"type": "integer", "minimum": 0},
          "vpn_participants": {"type": "integer", "minimum": 0}, "external_participants": {"type": "integer", "minimum": 0}, "transcoding_participants": {"type": "integer", "minimum": 0},
          "p95_drift_ms_24h": {"type": "integer", "minimum": 0, "nullable": true}, "laggard_events_24h": {"type": "integer", "minimum": 0},
          "decorator_active": {"type": "boolean"}, "decorator_status": {"type": "string", "enum": ["healthy", "degraded", "down", "unknown"]}
        }
      },
      "WatchInstellingen": {
        "type": "object", "additionalProperties": false,
        "required": ["admission", "max_participants", "group_pause_lane_hold_minutes", "group_meta_retention_hours", "sync_seed_enabled", "laggard_policy", "laggard_grace_seconds", "guest_user_ids", "kid_guardians"],
        "properties": {"admission": {"type": "string", "enum": ["waarschuwen", "blokkeren"]}, "max_participants": {"type": "integer", "minimum": 2, "maximum": 20}, "group_pause_lane_hold_minutes": {"type": "integer", "minimum": 0, "maximum": 120}, "group_meta_retention_hours": {"type": "integer", "minimum": 1, "maximum": 72}, "sync_seed_enabled": {"type": "boolean"}, "laggard_policy": {"type": "string", "enum": ["wachten", "doorgaan_na_wachttijd"]}, "laggard_grace_seconds": {"type": "integer", "minimum": 3, "maximum": 25}, "guest_user_ids": {"type": "array", "maxItems": 100, "items": {"type": "string", "format": "uuid"}}, "kid_guardians": {"type": "array", "maxItems": 100, "items": {"type": "object", "additionalProperties": false, "required": ["kid_user_id", "guardian_user_ids"], "properties": {"kid_user_id": {"type": "string", "format": "uuid"}, "guardian_user_ids": {"type": "array", "maxItems": 100, "items": {"type": "string", "format": "uuid"}}}}}}
      },
      "WatchInstellingenVerzoek": {
        "type": "object", "additionalProperties": false, "description": "Elk veld is optioneel; een ontbrekend veld blijft zoals het was",
        "properties": {"admission": {"type": "string", "enum": ["waarschuwen", "blokkeren"]}, "max_participants": {"type": "integer", "minimum": 2, "maximum": 20}, "group_pause_lane_hold_minutes": {"type": "integer", "minimum": 0, "maximum": 120}, "group_meta_retention_hours": {"type": "integer", "minimum": 1, "maximum": 72}, "sync_seed_enabled": {"type": "boolean"}, "laggard_policy": {"type": "string", "enum": ["wachten", "doorgaan_na_wachttijd"]}, "laggard_grace_seconds": {"type": "integer", "minimum": 3, "maximum": 25}, "guest_user_ids": {"type": "array", "maxItems": 100, "items": {"type": "string", "format": "uuid"}}, "kid_guardians": {"type": "array", "maxItems": 100, "items": {"type": "object", "additionalProperties": false, "required": ["kid_user_id", "guardian_user_ids"], "properties": {"kid_user_id": {"type": "string", "format": "uuid"}, "guardian_user_ids": {"type": "array", "maxItems": 100, "items": {"type": "string", "format": "uuid"}}}}}}
      },
      "WatchWisVerzoek": {
        "type": "object", "additionalProperties": false,
        "required": ["confirm"],
        "properties": {
          "confirm": {"type": "string", "enum": ["WISSEN"]}
        }
      },
      "WatchTelemetrie": {
        "type": "object", "additionalProperties": false,
        "required": ["group_id", "window_id", "window_started_at", "window_s", "samples", "drift_ms", "corrections", "buffer_events", "player", "settings_seed"],
        "properties": {
          "group_id": {"type": "string", "format": "uuid"},
          "window_id": {"type": "string", "format": "uuid", "description": "Gelijk aan de Idempotency-Key"},
          "window_started_at": {"type": "string", "format": "date-time", "description": "Hooguit een dag van de servertijd"},
          "window_s": {"type": "integer", "minimum": 1, "maximum": 60},
          "samples": {"type": "integer", "minimum": 0, "maximum": 1000},
          "drift_ms": {"type": "object", "additionalProperties": false, "required": ["p50", "p95", "max"], "description": "p50 <= p95 <= max", "properties": {"p50": {"type": "integer", "minimum": 0, "maximum": 600000}, "p95": {"type": "integer", "minimum": 0, "maximum": 600000}, "max": {"type": "integer", "minimum": 0, "maximum": 600000}}},
          "corrections": {"type": "object", "additionalProperties": false, "required": ["speed", "skip"], "properties": {"speed": {"type": "integer", "minimum": 0, "maximum": 1000}, "skip": {"type": "integer", "minimum": 0, "maximum": 1000}}},
          "buffer_events": {"type": "integer", "minimum": 0, "maximum": 1000},
          "player": {"type": "string", "enum": ["htmlvideoplayer", "htmlaudioplayer", "mpv", "onbekend"]},
          "settings_seed": {"type": "string", "enum": ["wt-1", "user", "none"]}
        }
      },
      "WatchGewist": {
        "type": "object", "additionalProperties": false,
        "required": ["deleted", "secret_removed"],
        "properties": {
          "deleted": {"type": "object", "additionalProperties": false, "required": ["wt_group_meta", "wt_metric_agg", "wt_metric_dag", "wt_invite", "wt_audit"], "properties": {"wt_group_meta": {"type": "integer", "minimum": 0}, "wt_metric_agg": {"type": "integer", "minimum": 0}, "wt_metric_dag": {"type": "integer", "minimum": 0}, "wt_invite": {"type": "integer", "minimum": 0}, "wt_audit": {"type": "integer", "minimum": 0}}},
          "secret_removed": {"type": "boolean"}
        }
      },
      "Discover": {
        "type": "object", "additionalProperties": false,
        "required": ["app_id", "source_version", "schema_version", "capabilities", "permissions", "limits", "timestamp_utc"],
        "properties": {
          "app_id": { "type": "string", "enum": ["jelly-leon"] },
          "source_version": { "type": "string" },
          "schema_version": { "type": "string", "enum": ["1.0"] },
          "capabilities": { "type": "array", "items": { "type": "string", "enum": ["read"] } },
          "permissions": { "type": "array", "items": { "type": "string" } },
          "limits": {
            "type": "object", "additionalProperties": false, "required": ["max_page_size", "max_body_bytes", "event_payload_max_bytes", "max_age_s"],
            "properties": {
              "max_page_size": { "type": "integer" },
              "max_body_bytes": { "type": "integer" },
              "event_payload_max_bytes": { "type": "integer" },
              "max_age_s": { "type": "object", "additionalProperties": { "type": "integer" } }
            }
          },
          "timestamp_utc": { "type": "string", "format": "date-time" }
        }
      },
      "HealthCheck": {
        "type": "object", "additionalProperties": false, "required": ["name", "status", "observed_at", "detail"],
        "properties": {
          "name": { "type": "string", "pattern": "^[a-z0-9_.-]{1,64}$" },
          "status": { "type": "string", "enum": ["healthy", "unknown", "degraded", "down"] },
          "observed_at": { "type": "string", "format": "date-time" },
          "detail": { "type": "object", "nullable": true }
        }
      },
      "Health": {
        "type": "object", "additionalProperties": false, "required": ["status", "observed_at", "reason_code", "checks"],
        "properties": {
          "status": { "type": "string", "enum": ["healthy", "unknown", "degraded", "down"], "description": "De slechtste check (healthy < unknown < degraded < down)" },
          "observed_at": { "type": "string", "format": "date-time" },
          "reason_code": { "type": "string" },
          "checks": { "type": "array", "items": { "$ref": "#/components/schemas/HealthCheck" } }
        }
      },
      "Item": {
        "type": "object", "required": ["id", "observed_at"], "description": "Alleen aantallen, codes, tijdstippen en ondoorzichtige ID's",
        "properties": { "id": { "type": "string" }, "observed_at": { "type": "string", "format": "date-time" } }
      },
      "ItemsPagina": {
        "type": "object", "additionalProperties": false, "required": ["type", "items", "observed_at", "next_cursor"],
        "properties": {
          "type": { "type": "string" },
          "items": { "type": "array", "items": { "$ref": "#/components/schemas/Item" } },
          "observed_at": { "type": "string", "format": "date-time" },
          "next_cursor": { "type": "string", "nullable": true }
        }
      },
      "Event": {
        "type": "object", "additionalProperties": false,
        "required": ["schema_version", "event_id", "source_app", "source_event_id", "event_type", "entity", "timestamp_utc", "trace_id", "correlation_id", "actor", "classification", "payload", "payload_ref"],
        "properties": {
          "schema_version": { "type": "string", "enum": ["1.0"] },
          "event_id": { "type": "string", "format": "uuid" },
          "source_app": { "type": "string", "enum": ["jelly-leon"] },
          "source_event_id": { "type": "string" },
          "event_type": { "type": "string", "pattern": "^[a-z0-9_]+\\.[a-z0-9_]+\\.[a-z0-9_]+$" },
          "entity": {
            "type": "object", "additionalProperties": false, "required": ["type", "id"],
            "properties": { "type": { "type": "string" }, "id": { "type": "string" } }
          },
          "timestamp_utc": { "type": "string", "format": "date-time" },
          "trace_id": { "type": "string", "format": "uuid" },
          "correlation_id": { "type": "string", "nullable": true },
          "actor": {
            "type": "object", "additionalProperties": false, "required": ["type", "id"],
            "properties": { "type": { "type": "string", "enum": ["system", "user", "ai", "flow"] }, "id": { "type": "string" } }
          },
          "classification": { "type": "string", "enum": ["internal"] },
          "payload": { "type": "object", "properties": {
            "ernst": { "type": "string", "enum": ["kritiek", "hoog", "middel", "laag", "info"] }
          } },
          "payload_ref": { "type": "string", "nullable": true }
        }
      },
      "EventsPagina": {
        "type": "object", "additionalProperties": false, "required": ["items", "next_cursor"],
        "properties": {
          "items": { "type": "array", "items": { "$ref": "#/components/schemas/Event" } },
          "next_cursor": { "type": "string", "nullable": true }
        }
      },
      "HubLink": {
        "type": "object", "additionalProperties": false,
        "required": ["status", "fingerprint", "service_id", "gepind_op", "jwt_sleutels", "policy_sleutels", "audience"],
        "properties": {
          "status": { "type": "string", "enum": ["not_linked", "linked"] },
          "reason": { "type": "string", "enum": ["koppelstatus_onleesbaar"] },
          "fingerprint": { "type": "string", "nullable": true, "description": "Vingerafdruk van de gepinde sleutelset (contract §4.5)" },
          "service_id": { "type": "string", "nullable": true },
          "gepind_op": { "type": "string", "format": "date-time", "nullable": true },
          "jwt_sleutels": { "type": "integer" },
          "policy_sleutels": { "type": "integer" },
          "audience": { "type": "string", "enum": ["jelly-leon"] }
        }
      },
      "HubLinkVerifyVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["keyset"],
        "properties": { "keyset": { "type": "object", "description": "De sleutelset zoals de Hub die toont (jwks en policy_public_key)" } }
      },
      "HubLinkVerify": {
        "type": "object", "additionalProperties": false, "required": ["fingerprint", "jwt_sleutels", "policy_sleutels"],
        "properties": { "fingerprint": { "type": "string" }, "jwt_sleutels": { "type": "integer" }, "policy_sleutels": { "type": "integer" } }
      },
      "HubLinkVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["keyset", "fingerprint", "service_id"],
        "properties": {
          "keyset": { "type": "object" },
          "fingerprint": { "type": "string", "maxLength": 64, "description": "Door de beheerder overgetikt uit de Hub" },
          "service_id": { "type": "string", "format": "uuid" }
        }
      },
      "Module": {
        "type": "object", "additionalProperties": false, "required": ["slug", "naam", "enabled", "item_types", "event_types", "job_types"],
        "properties": {
          "slug": { "type": "string" },
          "naam": { "type": "string" },
          "enabled": { "type": "boolean" },
          "item_types": { "type": "array", "items": { "type": "string" } },
          "event_types": { "type": "array", "items": { "type": "string" } },
          "job_types": { "type": "array", "items": { "type": "string" } }
        }
      },
      "Modules": {
        "type": "object", "additionalProperties": false, "required": ["items"],
        "properties": { "items": { "type": "array", "items": { "$ref": "#/components/schemas/Module" } } }
      },
      "ModuleVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["enabled"],
        "properties": { "enabled": { "type": "boolean" } }
      },
      "PrivacyRegel": {
        "type": "object", "additionalProperties": false, "required": ["module", "tabel", "gegeven", "doel", "bewaartermijn", "bij_verwijderen"],
        "properties": {
          "module": { "type": "string" }, "tabel": { "type": "string" }, "gegeven": { "type": "string" },
          "doel": { "type": "string" }, "bewaartermijn": { "type": "string" }, "bij_verwijderen": { "type": "string" }
        }
      },
      "PrivacyRegister": {
        "type": "object", "additionalProperties": false, "required": ["items"],
        "properties": { "items": { "type": "array", "items": { "$ref": "#/components/schemas/PrivacyRegel" } } }
      },
      "Kinderprofiel": {
        "type": "object", "additionalProperties": false, "required": ["status", "is_kid"],
        "properties": {
          "status": { "type": "string", "enum": ["geen_voorstel", "voorgesteld", "bevestigd_kind", "bevestigd_volwassene"] },
          "is_kid": { "type": "boolean" }
        }
      },
      "KinderprofielBevestiging": {
        "type": "object", "additionalProperties": false, "required": ["user_id", "is_kid"],
        "properties": {
          "user_id": { "type": "string", "description": "Account-ID uit Jellyfin, met of zonder streepjes" },
          "is_kid": { "type": "boolean" }
        }
      },
      "Planner": {
        "type": "object", "additionalProperties": false, "description": "Stand van de ene planner; alleen aantallen, tijden en vaste woorden",
        "required": ["observed_at", "zwaar_toegestaan", "licht_toegestaan", "reden", "redenen", "sessies", "software_transcodes", "rust_sinds", "mediaguard", "media_mount", "werker", "werker_reden", "leesfouten", "nachtvenster", "op_de_nas", "mediaguard_noodstop", "wachtrij", "achterstand", "grenzen", "budget"],
        "properties": {
          "observed_at": { "type": "string", "format": "date-time" },
          "zwaar_toegestaan": { "type": "boolean" },
          "licht_toegestaan": { "type": "boolean" },
          "reden": { "type": "string" },
          "redenen": { "type": "array", "items": { "type": "string" } },
          "sessies": { "type": "integer", "minimum": 0 },
          "software_transcodes": { "type": "integer", "minimum": 0 },
          "rust_sinds": { "type": "string", "format": "date-time" },
          "laatste_sessiestart": { "type": "string", "nullable": true, "format": "date-time" },
          "pauze_gevraagd_op": { "type": "string", "nullable": true, "format": "date-time" },
          "pauze_bevestigd_op": { "type": "string", "nullable": true, "format": "date-time" },
          "pauze_latentie_ms": { "type": "integer", "nullable": true, "minimum": 0 },
          "mediaguard": { "type": "string", "enum": ["onbekend", "ok", "geweigerd", "onbereikbaar"] },
          "media_mount": { "type": "string", "enum": ["alleen_lezen", "schrijfbaar", "onbekend"] },
          "werker": { "type": "string", "pattern": "^[a-z_]{1,40}$" },
          "werker_reden": { "type": "string", "pattern": "^[a-z_]{1,40}$" },
          "leesfouten": {
            "type": "object", "additionalProperties": false, "required": ["open", "bestanden", "drempel", "venster_minuten"],
            "properties": {
              "open": { "type": "boolean" },
              "open_sinds": { "type": "string", "nullable": true, "format": "date-time" },
              "bestanden": { "type": "integer", "minimum": 0 },
              "drempel": { "type": "integer" },
              "venster_minuten": { "type": "integer" }
            }
          },
          "nachtvenster": { "type": "boolean", "description": "Binnen het ene venster uit de pluginconfiguratie (Planner)" },
          "op_de_nas": { "type": "boolean", "description": "Onwaar alleen met JELLY_LEON_ONTWIKKELMACHINE=1; dan is MediaGuard onbekend geen stilstand" },
          "mediaguard_noodstop": { "type": "boolean" },
          "wachtrij": {
            "type": "object", "additionalProperties": false, "description": "De ene wachtrij van alle modules; hooguit één zware taak tegelijk",
            "required": ["wachtend", "beheerder_nu", "lopend", "meting", "klaar", "mislukt", "afgebroken", "laatste_afbraak", "laatste_fout"],
            "properties": {
              "wachtend": { "type": "integer", "minimum": 0 },
              "beheerder_nu": { "type": "boolean" },
              "lopend": {
                "type": "object", "nullable": true, "additionalProperties": false, "required": ["module", "jobtype", "sinds"],
                "properties": { "module": { "type": "string" }, "jobtype": { "type": "string" }, "sinds": { "type": "string", "nullable": true, "format": "date-time" } }
              },
              "meting": {
                "type": "object", "nullable": true, "additionalProperties": false, "description": "Laatste meting van al het batchwerk; threads alleen ter informatie",
                "required": ["processen", "threads", "rss_bytes", "kernen_bezig", "nice", "ionice", "affiniteit"],
                "properties": {
                  "processen": { "type": "integer", "minimum": 0 }, "threads": { "type": "integer", "minimum": 0 }, "rss_bytes": { "type": "integer", "minimum": 0 },
                  "kernen_bezig": { "type": "number", "nullable": true, "minimum": 0 }, "nice": { "type": "integer" },
                  "ionice": { "type": "string", "enum": ["geen", "realtime", "best_effort", "idle", "onbekend"] }, "affiniteit": { "type": "integer", "minimum": 0 }
                }
              },
              "klaar": { "type": "integer", "minimum": 0 },
              "mislukt": { "type": "integer", "minimum": 0 },
              "afgebroken": { "type": "integer", "minimum": 0 },
              "laatste_afbraak": { "type": "string", "nullable": true, "enum": ["threads_boven_grens", "geheugen_boven_grens", "grenzen_niet_gezet"] },
              "laatste_fout": { "type": "string", "nullable": true, "enum": ["geen_antwoord", "validation_error", "not_found", "media_read_failed", "media_decode_failed", "media_changed", "storage_unavailable", "dependency_unavailable", "onbekend"] }
            }
          },
          "achterstand": {
            "type": "array", "description": "Per module met zware taken: wachtende taken maal de gemeten gemiddelde duur; altijd een schatting",
            "items": {
              "type": "object", "additionalProperties": false, "required": ["module", "wachtend", "seconden", "soort"],
              "properties": {
                "module": { "type": "string" }, "wachtend": { "type": "integer", "minimum": 0 },
                "seconden": { "type": "integer", "nullable": true, "minimum": 0 }, "soort": { "type": "string", "enum": ["schatting"] }
              }
            }
          },
          "cgroup_marge_bytes": { "type": "integer", "nullable": true, "minimum": 0 },
          "mediaguard_in_encode": { "type": "integer", "minimum": 0, "description": "Aantal bestanden dat MediaGuard nu encodeert of verifieert; die slaat de planner over" },
          "taaktypen": {
            "type": "array", "description": "Per jobtype de opgegeven kosten (B03-078): een schatting per codecklasse, met de gemeten gemiddelde duur",
            "items": {
              "type": "object", "additionalProperties": false,
              "required": ["module", "jobtype", "kostenklasse", "threads", "prioriteit", "per_codec", "gemiddelde_duur_s", "tegengehouden", "soort"],
              "properties": {
                "module": { "type": "string" }, "jobtype": { "type": "string" },
                "kostenklasse": { "type": "string", "enum": ["geen", "cpulicht", "zwaar"] },
                "threads": { "type": "integer", "minimum": 1 }, "prioriteit": { "type": "integer" },
                "per_codec": {
                  "type": "array",
                  "items": {
                    "type": "object", "additionalProperties": false, "required": ["codecklasse", "geheugen_bytes", "cpu_s_per_media_s"],
                    "properties": { "codecklasse": { "type": "string" }, "geheugen_bytes": { "type": "integer", "minimum": 0 }, "cpu_s_per_media_s": { "type": "number", "minimum": 0 } }
                  }
                },
                "gemiddelde_duur_s": { "type": "number", "nullable": true, "minimum": 0 },
                "tegengehouden": { "type": "string", "nullable": true, "enum": ["mg_auth_missing"] },
                "soort": { "type": "string", "enum": ["schatting"] }
              }
            }
          },
          "grenzen": {
            "type": "object", "additionalProperties": false, "required": ["zware_taken", "threads", "batch_bytes", "pauze_seconden", "hervat_minuten", "venster", "alleen_venster", "kernmarge", "nice", "ionice"],
            "properties": {
              "zware_taken": { "type": "integer" }, "threads": { "type": "integer" }, "batch_bytes": { "type": "integer" },
              "pauze_seconden": { "type": "integer" }, "hervat_minuten": { "type": "integer" }, "venster": { "type": "string", "pattern": "^[0-2][0-9]:00-[0-2][0-9]:00$" },
              "alleen_venster": { "type": "boolean" }, "kernmarge": { "type": "number" }, "nice": { "type": "integer" }, "ionice": { "type": "string", "enum": ["idle"] }
            }
          },
          "budget": {
            "type": "object", "additionalProperties": false, "required": ["topologie", "batch_node", "gpu_voor_batch", "reden", "reserveringen", "hold_minuten", "live", "koppeling", "conflict", "verzadigd"],
            "properties": {
              "topologie": { "type": "string", "enum": ["onbekend", "two_gpu", "a310_only", "uhd770_only", "single_other", "none"] },
              "batch_node": { "type": "string", "enum": ["cpu", "geen"] },
              "gpu_voor_batch": { "type": "boolean" },
              "reden": { "type": "string" },
              "reserveringen": { "type": "object", "additionalProperties": { "type": "integer", "minimum": 0 } },
              "hold_minuten": { "type": "integer" },
              "live": { "type": "object", "nullable": true, "additionalProperties": false, "required": ["hardware", "software"], "description": "Lopende live-transcodes uit module Devices; null = onbekend (Devices uit)", "properties": { "hardware": { "type": "integer", "minimum": 0 }, "software": { "type": "integer", "minimum": 0 } } },
              "koppeling": { "type": "string", "enum": ["gekoppeld", "niet_gekoppeld", "onbekend"] },
              "conflict": { "type": "string", "enum": ["onbekend"] },
              "verzadigd": { "type": "integer", "minimum": 0 }
            }
          }
        }
      },
      "ModuleStatus": {
        "type": "object", "required": ["module", "bewaar_dagen", "observed_at"], "description": "Aantallen van de module; geen titels, namen of paden",
        "properties": {
          "module": { "type": "string" },
          "bewaar_dagen": { "type": "integer" },
          "observed_at": { "type": "string", "format": "date-time" }
        }
      },
      "QualityStatus": {
        "type": "object", "required": ["module", "state", "reason_code", "media_mount", "warnings", "observed_at"],
        "description": "Q1 (BOUWPLAN F4.5.3, deel fundament B03-050): toestand, mediamount en aantallen; geen titels, namen of paden",
        "properties": {
          "module": { "type": "string" },
          "state": { "type": "string", "enum": ["healthy", "degraded", "down", "unknown"] },
          "reason_code": { "type": "string", "enum": ["media_mount_writable", "media_mount_unknown", "storage_unavailable"], "nullable": true },
          "media_mount": { "type": "object", "additionalProperties": false, "required": ["read_only", "checked_at"],
            "properties": { "read_only": { "enum": [true, false, "unknown"], "description": "alleen-lezen volgens de mountvlag; unknown als dat niet vast te stellen is" }, "checked_at": { "type": "string", "format": "date-time" } } },
          "warnings": { "type": "object", "additionalProperties": false, "required": ["jellyfin_writes_to_media"],
            "properties": { "jellyfin_writes_to_media": { "type": "array", "items": { "type": "string", "enum": ["SaveLocalMetadata", "SaveSubtitlesWithMedia", "SaveTrickplayWithMedia", "SaveLyricsWithMedia", "MetadataSavers"] } } } },
          "bewaar_dagen": { "type": "integer" },
          "bevindingen": { "type": "integer", "minimum": 0 },
          "onderdrukt": { "type": "integer", "minimum": 0 },
          "per_code": { "type": "object", "additionalProperties": { "type": "integer" } },
          "scans": { "type": "integer", "minimum": 0 },
          "laatste_scan": { "type": "string", "format": "date-time", "nullable": true },
          "observed_at": { "type": "string", "format": "date-time" }
        }
      },
      "QualityFinding": {
        "type": "object", "additionalProperties": false,
        "required": ["finding_id", "item_id", "type", "category", "severity", "status", "coverage_level", "ranges", "measurements", "log_source", "reason_code", "detector", "verification", "file", "created_at", "updated_at", "etag", "evidence_id", "severity_original", "suppressed"],
        "description": "Q4 (B03-051): een bevinding met ernst en status; geen paden of titels",
        "properties": {
          "finding_id": { "type": "string", "format": "uuid" },
          "item_id": { "type": "string" },
          "type": { "type": "string" },
          "category": { "type": "string", "enum": ["video", "audio", "taal", "ondertitel", "opslag"] },
          "severity": { "type": "string", "enum": ["hoog", "middel", "aanwijzing", "onbekend"] },
          "status": { "type": "string", "enum": ["open", "geverifieerd", "bevestigd", "onterecht", "herstel_aangevraagd", "opgelost", "vervallen", "heropend"] },
          "coverage_level": { "type": "string", "enum": ["0", "1", "1.5", "2", "3"] },
          "ranges": { "type": "array", "items": { "type": "object", "additionalProperties": false, "required": ["start_s", "end_s", "localized"], "properties": { "start_s": { "type": "number" }, "end_s": { "type": "number" }, "localized": { "type": "boolean" } } } },
          "measurements": { "type": "object" },
          "log_source": { "type": "string", "nullable": true, "enum": ["demuxer", "decoder", "output", null] },
          "reason_code": { "type": "string", "nullable": true },
          "detector": { "type": "object", "additionalProperties": false, "required": ["name", "version"], "properties": { "name": { "type": "string" }, "version": { "type": "string" }, "thresholds": { "type": "object" } } },
          "evidence_id": { "type": "string", "format": "uuid", "nullable": true },
          "severity_original": { "type": "string", "nullable": true, "description": "de ernst vóór een automatische verlaging naar aanwijzing" },
          "suppressed": { "type": "boolean" },
          "suppression_id": { "type": "string", "format": "uuid", "nullable": true, "description": "alleen in het antwoord op feedback onterecht (Q6)" },
          "verification": { "type": "object", "additionalProperties": false, "required": ["reproduced", "runs", "last_run_at"], "properties": { "reproduced": { "type": "boolean" }, "runs": { "type": "integer", "minimum": 0 }, "last_run_at": { "type": "string", "format": "date-time" } } },
          "file": { "type": "object", "additionalProperties": false, "required": ["fingerprint"], "properties": { "fingerprint": { "type": "string", "nullable": true } } },
          "created_at": { "type": "string", "format": "date-time" },
          "updated_at": { "type": "string", "format": "date-time" },
          "etag": { "type": "string" }
        }
      },
      "QualityItem": {
        "type": "object", "additionalProperties": false, "required": ["item_id", "coverage", "findings"],
        "description": "Q2 (B03-051): dekking per niveau en bevindingen; het label van een steekproef is nooit 'volledig'",
        "properties": {
          "item_id": { "type": "string" },
          "coverage": { "type": "object", "additionalProperties": false, "required": ["level0", "level1", "level1_5", "level2", "level3", "label", "last_checked_at"],
            "properties": { "level0": { "type": "boolean" }, "level1": { "type": "boolean" }, "level1_5": { "type": "boolean" }, "level2": { "type": "boolean" }, "level3": { "type": "boolean" },
              "label": { "type": "string" }, "last_checked_at": { "type": "string", "format": "date-time", "nullable": true } } },
          "findings": { "type": "array", "items": { "$ref": "#/components/schemas/QualityFinding" } }
        }
      },
      "QualityBevindingen": {
        "type": "object", "additionalProperties": false, "required": ["items", "next_cursor"], "description": "Q3 (B03-051): een pagina bevindingen met cursor",
        "properties": { "items": { "type": "array", "items": { "$ref": "#/components/schemas/QualityFinding" } }, "next_cursor": { "type": "string", "nullable": true } }
      },
      "QualityEvidence": {
        "type": "object", "additionalProperties": false, "required": ["evidence_id", "finding_id", "created_at"],
        "description": "Q5 (B03-055): bewijs per bevinding; nooit een pad, titel of ondertiteltekst",
        "properties": {
          "evidence_id": { "type": "string", "format": "uuid" }, "finding_id": { "type": "string", "format": "uuid" }, "created_at": { "type": "string", "format": "date-time" },
          "windows": { "type": "array", "items": { "type": "object", "additionalProperties": false, "required": ["start_s", "end_s"], "properties": { "start_s": { "type": "number" }, "end_s": { "type": "number" } } } },
          "measurements": { "type": "object" },
          "log_excerpt": { "type": "array", "maxItems": 40, "items": { "type": "object", "additionalProperties": false, "properties": { "t_s": { "type": "number", "nullable": true }, "source": { "type": "string" }, "line": { "type": "string", "maxLength": 300 } } } },
          "ffmpeg_version": { "type": "string", "nullable": true }, "tool_versions": { "type": "object", "nullable": true },
          "detector": { "type": "object" }, "probe_sha256": { "type": "string" }, "file_fingerprint": { "type": "string", "nullable": true },
          "track_keys": { "type": "array", "items": { "type": "string" } }, "bytes_read": { "type": "integer", "minimum": 0 }
        }
      },
      "WatchTogetherStatsItem": {
        "type": "object", "additionalProperties": false,
        "required": ["id", "type", "observed_at", "active_groups", "participants", "followers", "vpn_participants", "external_participants", "transcoding_participants", "p95_drift_ms_24h", "laggard_events_24h", "decorator_active", "decorator_status"],
        "description": "B03-029: connector-item watch_together_stats; alleen aantallen en vaste woorden, nooit een naam, titel, pad, IP-adres of chattekst. decorator_status is unknown als de decorator niet te bepalen is",
        "properties": {
          "id": { "type": "string", "enum": ["watch_together_stats"] }, "type": { "type": "string", "enum": ["watch_together_stats"] }, "observed_at": { "type": "string", "format": "date-time" },
          "active_groups": { "type": "integer", "minimum": 0 }, "participants": { "type": "integer", "minimum": 0 }, "followers": { "type": "integer", "minimum": 0 },
          "vpn_participants": { "type": "integer", "minimum": 0 }, "external_participants": { "type": "integer", "minimum": 0 }, "transcoding_participants": { "type": "integer", "minimum": 0 },
          "p95_drift_ms_24h": { "type": "integer", "minimum": 0, "nullable": true }, "laggard_events_24h": { "type": "integer", "minimum": 0 },
          "decorator_active": { "type": "boolean" }, "decorator_status": { "type": "string", "enum": ["healthy", "degraded", "down", "unknown"] }
        }
      },
      "DeviceItem": {
        "type": "object", "additionalProperties": false, "required": ["id", "observed_at", "device_class", "role", "devices", "inactive"],
        "description": "B03-069: connector-item device; één item per apparaatklasse en rol met aantallen; nooit een apparaatnaam, account, titel, pad of tijdstip per apparaat",
        "properties": {
          "id": { "type": "string", "pattern": "^o_[0-9a-f]{32}$" }, "observed_at": { "type": "string", "format": "date-time" },
          "device_class": { "type": "string", "enum": ["tv", "browser", "mobile", "desktop", "other", "unknown"] },
          "role": { "type": "string", "enum": ["jelly_leon_web", "jelly_leon_app", "official_app_serverweb", "stock_native", "unknown"] },
          "devices": { "type": "integer", "minimum": 0 }, "inactive": { "type": "integer", "minimum": 0 }
        }
      },
      "PlaybackStatsItem": {
        "type": "object", "additionalProperties": false,
        "required": ["id", "observed_at", "device_class", "role", "window", "sessies", "actief", "direct_play", "direct_stream", "transcodes", "hardware_transcodes"],
        "description": "B03-069: connector-item playback_stats; afspeelsessies van de laatste 24 uur per apparaatklasse en rol; geen uitsplitsing per apparaat",
        "properties": {
          "id": { "type": "string", "pattern": "^o_[0-9a-f]{32}$" }, "observed_at": { "type": "string", "format": "date-time" },
          "device_class": { "type": "string", "enum": ["tv", "browser", "mobile", "desktop", "other", "unknown"] },
          "role": { "type": "string", "enum": ["jelly_leon_web", "jelly_leon_app", "official_app_serverweb", "stock_native", "unknown"] },
          "window": { "type": "string", "enum": ["24h"] },
          "sessies": { "type": "integer", "minimum": 0 }, "actief": { "type": "integer", "minimum": 0 }, "direct_play": { "type": "integer", "minimum": 0 },
          "direct_stream": { "type": "integer", "minimum": 0 }, "transcodes": { "type": "integer", "minimum": 0 }, "hardware_transcodes": { "type": "integer", "minimum": 0 }
        }
      },
      "GpuLaneItem": {
        "type": "object", "additionalProperties": false, "required": ["id", "observed_at", "topologie", "live", "mediaguard", "capaciteit", "stand"],
        "description": "B03-069/B03-063: connector-item gpu_lane; per nodeklasse en de CPU alleen aantallen en vaste woorden",
        "properties": {
          "id": { "type": "string", "enum": ["a310_class", "uhd770_class", "gpu", "cpu"] }, "observed_at": { "type": "string", "format": "date-time" },
          "topologie": { "type": "string" }, "live": { "type": "integer", "minimum": 0, "nullable": true },
          "mediaguard": { "type": "integer", "minimum": 0, "nullable": true }, "capaciteit": { "type": "integer", "minimum": 0, "nullable": true },
          "stand": { "type": "string", "enum": ["ok", "full", "unknown"] }
        }
      },
      "ConnectorBewijs": {
        "type": "object", "additionalProperties": false, "required": ["id", "finding_id", "observed_at", "created_at", "windows", "measurements", "detector", "verification"],
        "description": "B03-058: bewijs bij een ondoorzichtig ID voor de Hub; alleen meetwaarden, tijdvensters en de detector; nooit een logfragment, pad, titel of beeld",
        "properties": {
          "id": { "type": "string" }, "finding_id": { "type": "string" }, "observed_at": { "type": "string", "format": "date-time" }, "created_at": { "type": "string", "format": "date-time" },
          "windows": { "type": "array", "items": { "type": "object", "additionalProperties": false, "required": ["start_s", "end_s"], "properties": { "start_s": { "type": "number" }, "end_s": { "type": "number" } } } },
          "measurements": { "type": "object" },
          "detector": { "type": "object", "additionalProperties": false, "required": ["name", "version", "thresholds"], "properties": { "name": { "type": "string" }, "version": { "type": "string" }, "thresholds": { "type": "object" } } },
          "verification": { "type": "object", "additionalProperties": false, "required": ["reproduced", "runs"], "properties": { "reproduced": { "type": "boolean" }, "runs": { "type": "integer", "minimum": 0 } } }
        }
      },
      "QualityFeedbackVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["verdict", "scope"], "description": "Q6: oordeel met bereik; de notitie wordt gecontroleerd en niet bewaard",
        "properties": { "verdict": { "type": "string", "enum": ["bevestigd", "onterecht"] }, "scope": { "type": "string", "enum": ["bestand", "serie", "bibliotheek"] }, "note": { "type": "string", "maxLength": 500 } }
      },
      "QualityMiniaturenVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["count"], "description": "Q5b: geeft 501 zolang BG-24 geen miniaturen toestaat",
        "properties": { "count": { "type": "integer", "minimum": 1, "maximum": 3 } }
      },
      "QualityMeldVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["kind"], "description": "Q8: geeft 501 zolang Quality.UserReports uit staat",
        "properties": { "kind": { "type": "string", "enum": ["beeld_hapert", "geluid_valt_weg", "verkeerde_taal", "ondertitel_loopt_niet_gelijk", "anders"] }, "position_s": { "type": "number", "nullable": true } }
      },
      "QualityMeldAntwoord": { "type": "object", "description": "Q8: wordt nooit geleverd zolang de functie uit staat (501)" },
      "QualityMiniaturen": { "type": "object", "description": "Q5b: wordt nooit geleverd zolang de functie uit staat (501)" },
      "QualityRegel": {
        "type": "object", "additionalProperties": false, "required": ["suppression_id", "scope", "detector", "params", "created_at"],
        "properties": {
          "suppression_id": { "type": "string", "format": "uuid" },
          "scope": { "type": "object", "additionalProperties": false, "required": ["kind", "id"], "properties": { "kind": { "type": "string", "enum": ["bestand", "serie", "bibliotheek"] }, "id": { "type": "string" } } },
          "detector": { "type": "string" }, "params": { "type": "object" }, "created_at": { "type": "string", "format": "date-time" }
        }
      },
      "QualityRegels": {
        "type": "object", "additionalProperties": false, "required": ["items"], "description": "Q9: de onderdrukkingsregels (zonder auteur)",
        "properties": { "items": { "type": "array", "items": { "$ref": "#/components/schemas/QualityRegel" } } }
      },
      "QualityRegelVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["scope", "detector"], "description": "Q9: een onderdrukking voor een detector op een bestand, serie of bibliotheek",
        "properties": {
          "scope": { "type": "object", "additionalProperties": false, "required": ["kind", "id"], "properties": { "kind": { "type": "string", "enum": ["bestand", "serie", "bibliotheek"] }, "id": { "type": "string" } } },
          "detector": { "type": "string" }, "params": { "type": "object" }
        }
      },
      "QualityHerstelverzoek": {
        "type": "object", "additionalProperties": false, "required": ["request_id", "kind", "item_id", "finding_ids", "state", "route", "created_at", "updated_at"],
        "description": "Q11: een herstelverzoek; in v1 altijd handmatig in MediaGuard, nooit uitgevoerd door Jelly Leon",
        "properties": {
          "request_id": { "type": "string", "format": "uuid" }, "kind": { "type": "string", "enum": ["quality_repair"] }, "item_id": { "type": "string" },
          "finding_ids": { "type": "array", "items": { "type": "string", "format": "uuid" } },
          "state": { "type": "string", "enum": ["handmatig_in_mediaguard", "bij_mediaguard", "vervangen", "readback_ok", "readback_mislukt"] },
          "route": { "type": "object", "additionalProperties": false, "required": ["available", "reason_code"], "properties": { "available": { "type": "boolean" }, "reason_code": { "type": "string" } } },
          "created_at": { "type": "string", "format": "date-time" }, "updated_at": { "type": "string", "format": "date-time" }
        }
      },
      "QualityHerstelverzoeken": {
        "type": "object", "additionalProperties": false, "required": ["items", "next_cursor"], "description": "Q11: een pagina herstelverzoeken",
        "properties": { "items": { "type": "array", "items": { "$ref": "#/components/schemas/QualityHerstelverzoek" } }, "next_cursor": { "type": "string", "nullable": true } }
      },
      "MediaGuardVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["kind", "item_id", "finding_ids"], "description": "F4.5.4: herstel van een of meer bevindingen aanvragen; de notitie wordt gecontroleerd en niet bewaard",
        "properties": {
          "kind": { "type": "string", "enum": ["quality_repair"] }, "item_id": { "type": "string" },
          "finding_ids": { "type": "array", "minItems": 1, "maxItems": 10, "items": { "type": "string", "format": "uuid" } }, "note": { "type": "string", "maxLength": 500 }
        }
      },
      "MediaGuardVerzoekAntwoord": {
        "type": "object", "additionalProperties": false, "required": ["request_id", "state", "route", "mediaguard_context", "suggestion", "deeplink"],
        "description": "F4.5.4: in v1 altijd handmatig_in_mediaguard; er is nooit een gesimuleerd succes",
        "properties": {
          "request_id": { "type": "string", "format": "uuid" }, "state": { "type": "string", "enum": ["handmatig_in_mediaguard"] },
          "route": { "type": "object", "additionalProperties": false, "required": ["available", "reason_code"], "properties": { "available": { "type": "boolean" }, "reason_code": { "type": "string", "enum": ["contract_not_allowed", "ambiguous_mg_item"] } } },
          "mediaguard_context": { "type": "object", "additionalProperties": false, "required": ["mg_item", "wanted_id", "quarantine_id", "emergency_stop", "audio_verdict"],
            "properties": { "mg_item": { "type": "object", "nullable": true }, "wanted_id": { "type": "integer", "nullable": true }, "quarantine_id": { "type": "integer", "nullable": true }, "emergency_stop": { "type": "boolean", "nullable": true }, "audio_verdict": { "type": "object", "nullable": true } } },
          "suggestion": { "type": "object", "additionalProperties": false, "required": ["text_nl", "handling", "risk_hint", "ai_may_propose", "preselected"],
            "properties": { "text_nl": { "type": "string" }, "handling": { "type": "string" }, "risk_hint": { "type": "string" }, "ai_may_propose": { "type": "boolean" }, "preselected": { "type": "boolean" } } },
          "deeplink": { "type": "string", "nullable": true }
        }
      },
      "QualityDetectoren": {
        "type": "object", "additionalProperties": false, "required": ["items"], "description": "Precisie per detector en of ze automatisch naar aanwijzing is gezakt",
        "properties": { "items": { "type": "array", "items": { "type": "object", "additionalProperties": false, "required": ["detector", "confirmed", "dismissed", "precision", "lowered"],
          "properties": { "detector": { "type": "string" }, "confirmed": { "type": "integer" }, "dismissed": { "type": "integer" }, "precision": { "type": "number", "nullable": true }, "lowered": { "type": "boolean" } } } } }
      },
      "QualityDetectorTerug": {
        "type": "object", "additionalProperties": false, "required": ["detector", "lowered"], "properties": { "detector": { "type": "string" }, "lowered": { "type": "boolean" } }
      },
      "QualityScanVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["level"], "description": "Q7: niveau 0, 1 of 1.5; 2 en 3 volgen in S-G3-12 en geven 501",
        "properties": { "level": { "type": "string", "enum": ["0", "1", "1.5", "2", "3"] }, "reason": { "type": "string", "enum": ["handmatig", "melding"] } }
      },
      "QualityScanTaak": {
        "type": "object", "additionalProperties": false, "required": ["job_id", "position", "eta_s"], "description": "Q7: de geplande taak",
        "properties": { "job_id": { "type": "string", "format": "uuid" }, "position": { "type": "integer", "nullable": true, "minimum": 0 }, "eta_s": { "type": "integer", "nullable": true, "minimum": 0 } }
      },
      "RecVergeten": {
        "type": "object", "additionalProperties": false, "required": ["deleted", "jellyfin_history_untouched", "copies_expire_before"], "description": "Gewiste eigen F2-rijen; Jellyfin-kijkgeschiedenis, favorieten en Likes blijven staan",
        "properties": {
          "deleted": { "type": "object", "additionalProperties": false, "required": ["feedback", "onboarding", "settings", "interactions", "household", "cache_entries"],
            "properties": { "feedback": { "type": "integer", "minimum": 0 }, "onboarding": { "type": "integer", "minimum": 0 }, "settings": { "type": "integer", "minimum": 0 },
              "interactions": { "type": "integer", "minimum": 0 }, "household": { "type": "integer", "minimum": 0 }, "cache_entries": { "type": "integer", "minimum": 0 } } },
          "jellyfin_history_untouched": { "type": "boolean", "enum": [true] },
          "copies_expire_before": { "type": "string", "format": "date-time" }
        }
      },
      "RecVergetenVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["confirm"],
        "properties": { "confirm": { "type": "string", "enum": ["WIS"] } }
      },
      "RecFeedbackVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["item_id", "kind"],
        "properties": {
          "item_id": { "type": "string", "format": "uuid" },
          "kind": { "type": "string", "enum": ["not_interested", "more_like_this", "less_like_this"] },
          "scope": { "type": "string", "enum": ["item", "series", "collection", "genre"], "default": "item" },
          "genre": { "type": "string", "maxLength": 80, "description": "Verplicht bij scope genre; alleen een genre van dit item" }
        }
      },
      "RecFeedback": {
        "type": "object", "additionalProperties": false, "required": ["feedback_id", "item_id", "kind", "scope", "created_at", "undo_until"],
        "properties": {
          "feedback_id": { "type": "string", "format": "uuid" },
          "item_id": { "type": "string", "format": "uuid" },
          "kind": { "type": "string", "enum": ["not_interested", "more_like_this", "less_like_this"] },
          "scope": { "type": "string", "enum": ["item", "series", "collection", "genre"] },
          "created_at": { "type": "string", "format": "date-time" },
          "undo_until": { "type": "string", "format": "date-time", "nullable": true }
        }
      },
      "RecFeedbackLijst": {
        "type": "object", "additionalProperties": false, "required": ["items", "next_cursor"],
        "properties": {
          "items": { "type": "array", "items": { "type": "object", "additionalProperties": false, "required": ["feedback_id", "item_id", "kind", "scope", "genre", "created_at"],
            "properties": {
              "feedback_id": { "type": "string", "format": "uuid" },
              "item_id": { "type": "string", "format": "uuid" },
              "kind": { "type": "string", "enum": ["not_interested", "more_like_this", "less_like_this"] },
              "scope": { "type": "string", "enum": ["item", "series", "collection", "genre"] },
              "genre": { "type": "string", "nullable": true },
              "created_at": { "type": "string", "format": "date-time" } } } },
          "next_cursor": { "type": "string", "format": "uuid", "nullable": true }
        }
      },
      "RecOnboardingVerzoek": {
        "type": "object", "additionalProperties": false,
        "properties": {
          "genres": { "type": "array", "maxItems": 10, "items": { "type": "string", "maxLength": 80 } },
          "liked_item_ids": { "type": "array", "maxItems": 20, "items": { "type": "string", "format": "uuid" } },
          "skipped": { "type": "boolean", "default": false }
        }
      },
      "RecOnboarding": {
        "type": "object", "additionalProperties": false, "required": ["genres", "liked_item_ids", "skipped"],
        "properties": {
          "genres": { "type": "array", "items": { "type": "string" } },
          "liked_item_ids": { "type": "array", "items": { "type": "string", "format": "uuid" } },
          "skipped": { "type": "boolean" }
        }
      },
      "Leeg": { "description": "Geen inhoud (204)" },
      "RecExport": {
        "type": "object", "additionalProperties": false,
        "required": ["created_at", "expires_at", "module", "schema_version", "file", "sha256", "include_interactions", "counts"],
        "properties": {
          "created_at": { "type": "string", "format": "date-time" },
          "expires_at": { "type": "string", "format": "date-time" },
          "module": { "type": "string" },
          "schema_version": { "type": "integer" },
          "file": { "type": "string" },
          "sha256": { "type": "string" },
          "include_interactions": { "type": "boolean" },
          "counts": { "type": "object", "additionalProperties": { "type": "integer", "minimum": 0 } }
        }
      },
      "RecKopieenGewist": {
        "type": "object", "additionalProperties": false, "required": ["copies", "exports", "deleted"],
        "properties": {
          "copies": { "type": "integer", "minimum": 0 },
          "exports": { "type": "integer", "minimum": 0 },
          "deleted": { "type": "integer", "minimum": 0, "description": "Totaal: copies + exports" }
        }
      },
      "RecEvaluatieVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["dataset"],
        "properties": { "dataset": { "type": "string", "enum": ["local_holdout"], "description": "d_syn en d_ml draaien alleen in het harnas" } }
      },
      "RecEvaluatieTaak": {
        "type": "object", "additionalProperties": false, "required": ["run_id"],
        "properties": { "run_id": { "type": "string", "pattern": "^eval-[0-9]{14}-[0-9a-f]{8}$" } }
      },
      "RecEvaluatie": {
        "type": "object", "additionalProperties": false, "required": ["run_id", "dataset", "finished_at", "ndcg10", "recall10", "baseline_best", "users", "claim"],
        "description": "Alleen aggregaten; geen gebruikers of items",
        "properties": {
          "run_id": { "type": "string" },
          "dataset": { "type": "string", "enum": ["local_holdout"] },
          "finished_at": { "type": "string", "format": "date-time" },
          "ndcg10": { "type": "number", "minimum": 0, "maximum": 1 },
          "recall10": { "type": "number", "minimum": 0, "maximum": 1 },
          "baseline_best": { "type": "object", "additionalProperties": false, "required": ["name", "ndcg10"],
            "properties": { "name": { "type": "string", "enum": ["pop"] }, "ndcg10": { "type": "number", "minimum": 0, "maximum": 1 } } },
          "users": { "type": "integer", "minimum": 0 },
          "claim": { "type": "string", "enum": ["aantoonbaar_beter", "beter_dan_standaardinstelling", "functioneel_synthetisch", "niet_aangetoond"] }
        }
      },
      "RecExportVerzoek": {
        "type": "object", "additionalProperties": false,
        "properties": { "include_interactions": { "type": "boolean", "enum": [false], "default": false, "description": "Interacties en huishoudsignalen komen nooit in een export (true geeft 422)" } }
      },
      "RecExportTaak": {
        "type": "object", "additionalProperties": false, "required": ["export_id"],
        "properties": { "export_id": { "type": "string" } }
      },
      "RecExports": {
        "type": "array", "description": "Alleen de eigen F2-exports, nieuwste eerst; path is relatief aan de modulemap",
        "items": { "type": "object", "additionalProperties": false, "required": ["export_id", "path", "bytes", "sha256", "created_at", "expires_at"],
          "properties": {
            "export_id": { "type": "string" },
            "path": { "type": "string" },
            "bytes": { "type": "integer", "minimum": 0 },
            "sha256": { "type": "string", "nullable": true },
            "created_at": { "type": "string", "format": "date-time", "nullable": true },
            "expires_at": { "type": "string", "format": "date-time", "nullable": true } } }
      },
      "RecWezenOpruimVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["export_id"],
        "properties": { "export_id": { "type": "string", "description": "Een eigen export van hoogstens 24 uur oud" } }
      },
      "RecWezenOpgeruimd": {
        "type": "object", "additionalProperties": false, "required": ["deleted"],
        "properties": { "deleted": { "type": "integer", "minimum": 0 } }
      },
      "RecWezenBevestigd": {
        "type": "object", "additionalProperties": false, "required": ["confirmed"],
        "properties": { "confirmed": { "type": "boolean" } }
      },
      "RecProviderVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["library_id", "type"],
        "properties": {
          "library_id": { "type": "string", "format": "uuid" },
          "type": { "type": "string", "enum": ["Movie", "Series"] }
        }
      },
      "RecProviderVolgorde": {
        "type": "object", "additionalProperties": false, "required": ["library_id", "type", "order", "first"],
        "properties": {
          "library_id": { "type": "string" },
          "type": { "type": "string" },
          "order": { "type": "array", "items": { "type": "string" } },
          "first": { "type": "boolean" }
        }
      },
      "RecVerwijderVoorbereid": {
        "type": "object", "additionalProperties": false, "required": ["restored", "pending", "export"],
        "properties": {
          "restored": { "type": "array", "items": { "type": "object", "additionalProperties": false, "required": ["library_id", "type"], "properties": { "library_id": { "type": "string" }, "type": { "type": "string" } } } },
          "pending": { "type": "array", "items": { "type": "object", "additionalProperties": false, "required": ["library_id", "type", "reason"], "properties": { "library_id": { "type": "string" }, "type": { "type": "string" }, "reason": { "type": "string" } } } },
          "export": { "$ref": "#/components/schemas/RecExport" },
          "restored_libraries": { "type": "integer", "minimum": 0 },
          "export_id": { "type": "string" }
        }
      },
      "RecProviderHerstelVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["library_id"],
        "properties": { "library_id": { "type": "string", "format": "uuid" } }
      },
      "RecProviderHerstel": {
        "type": "object", "additionalProperties": false, "required": ["restored", "pending", "readback_ok"],
        "properties": {
          "restored": { "type": "array", "items": { "type": "object", "additionalProperties": false, "required": ["library_id", "type"], "properties": { "library_id": { "type": "string" }, "type": { "type": "string" } } } },
          "pending": { "type": "array", "items": { "type": "object", "additionalProperties": false, "required": ["library_id", "type", "reason"], "properties": { "library_id": { "type": "string" }, "type": { "type": "string" }, "reason": { "type": "string" } } } },
          "readback_ok": { "type": "boolean" }
        }
      },
      "RecTaak": {
        "type": "object", "additionalProperties": false, "required": ["job_id", "state"],
        "properties": { "job_id": { "type": "string", "format": "uuid" }, "state": { "type": "string", "enum": ["queued"] } }
      },
      "RecStatus": {
        "type": "object", "required": ["module", "observed_at", "status", "reason_code", "model", "embeddings", "provider_order", "libraries_without_order", "last_evaluation"],
        "description": "F2.5.4 zonder gegevens per gebruiker, plus de aantallen van ModuleStatus",
        "properties": {
          "module": { "type": "string" },
          "observed_at": { "type": "string", "format": "date-time" },
          "status": { "type": "string", "enum": ["healthy", "degraded", "down", "unknown"] },
          "reason_code": { "type": "string", "enum": ["provider_order_not_first", "rebuild_failed", "rebuild_not_allowed", "orphan_surge", "store_unavailable"], "nullable": true },
          "model": { "type": "object", "additionalProperties": false, "required": ["version", "trained_at", "items", "users_warm", "users_cold", "last_rebuild_ms", "pss_delta_mib"],
            "properties": {
              "version": { "type": "string" },
              "trained_at": { "type": "string", "format": "date-time", "nullable": true },
              "items": { "type": "integer", "minimum": 0 },
              "users_warm": { "type": "integer", "minimum": 0 },
              "users_cold": { "type": "integer", "minimum": 0 },
              "last_rebuild_ms": { "type": "integer", "nullable": true },
              "pss_delta_mib": { "type": "integer", "nullable": true, "description": "Niet gemeten (null)" } } },
          "embeddings": { "type": "object", "additionalProperties": false, "required": ["mode", "status", "model_name", "model_digest", "dim", "coverage"],
            "properties": {
              "mode": { "type": "string", "enum": ["off"] },
              "status": { "type": "string", "enum": ["off"] },
              "model_name": { "type": "string", "nullable": true },
              "model_digest": { "type": "string", "nullable": true },
              "dim": { "type": "integer", "nullable": true },
              "coverage": { "type": "integer", "nullable": true } } },
          "provider_order": { "type": "array", "items": { "type": "object", "additionalProperties": false, "required": ["library_id", "library_kind", "type", "order_set", "first"],
            "properties": {
              "library_id": { "type": "string" },
              "library_kind": { "type": "string", "enum": ["movies", "tvshows", "mixed", "other"] },
              "type": { "type": "string", "enum": ["Movie", "Series"] },
              "order_set": { "type": "boolean" },
              "first": { "type": "boolean" } } } },
          "libraries_without_order": { "type": "integer", "minimum": 0 },
          "last_evaluation": { "type": "object", "nullable": true, "additionalProperties": false, "required": ["run_id", "dataset", "finished_at", "ndcg10", "recall10", "baseline_best", "users", "claim"], "description": "De laatst afgeronde evaluatierun (RecEvaluatie), of null", "properties": { "run_id": { "type": "string" }, "dataset": { "type": "string", "enum": ["local_holdout"] }, "finished_at": { "type": "string", "format": "date-time" }, "ndcg10": { "type": "number", "minimum": 0, "maximum": 1 }, "recall10": { "type": "number", "minimum": 0, "maximum": 1 }, "baseline_best": { "type": "object", "additionalProperties": false, "required": ["name", "ndcg10"], "properties": { "name": { "type": "string", "enum": ["pop"] }, "ndcg10": { "type": "number", "minimum": 0, "maximum": 1 } } }, "users": { "type": "integer", "minimum": 0 }, "claim": { "type": "string", "enum": ["aantoonbaar_beter", "beter_dan_standaardinstelling", "functioneel_synthetisch", "niet_aangetoond"] } } }
        }
      },
      "RecReden": {
        "type": "object", "additionalProperties": false, "required": ["code", "text_nl", "ref_item_id"],
        "properties": {
          "code": { "type": "string", "enum": ["because_watched", "because_favorite", "genre_match", "same_director", "same_actor", "same_collection", "same_studio", "onboarding_choice", "household_popular", "highly_rated", "recently_added", "semantic_match", "exploration"] },
          "text_nl": { "type": "string", "description": "Noemt nooit een ander profiel of een titel" },
          "ref_item_id": { "type": "string", "format": "uuid", "nullable": true, "description": "Alleen een item uit de eigen geschiedenis" }
        }
      },
      "RecAanbeveling": {
        "type": "object", "additionalProperties": false, "required": ["item_id", "item_type", "is_anime", "score", "exploration", "reasons"],
        "properties": {
          "item_id": { "type": "string", "format": "uuid" },
          "item_type": { "type": "string", "enum": ["Movie", "Series"] },
          "is_anime": { "type": "boolean" },
          "score": { "type": "number", "minimum": 0, "maximum": 1 },
          "exploration": { "type": "boolean" },
          "reasons": { "type": "array", "items": { "$ref": "#/components/schemas/RecReden" } }
        }
      },
      "RecLijst": {
        "type": "object", "additionalProperties": false, "required": ["items"], "description": "Alleen items binnen de toegang van de aanvrager",
        "properties": { "items": { "type": "array", "items": { "$ref": "#/components/schemas/RecAanbeveling" } } }
      },
      "RecThuis": {
        "type": "object", "additionalProperties": false, "required": ["generated_at", "user_state", "rows"],
        "properties": {
          "generated_at": { "type": "string", "format": "date-time" },
          "user_state": { "type": "string", "enum": ["cold", "warm"] },
          "rows": { "type": "array", "items": { "type": "object", "additionalProperties": false, "required": ["row_id", "kind", "title_nl", "seed_item_id", "items"],
            "properties": {
              "row_id": { "type": "string" },
              "kind": { "type": "string", "enum": ["for_you"] },
              "title_nl": { "type": "string" },
              "seed_item_id": { "type": "string", "format": "uuid", "nullable": true },
              "items": { "type": "array", "items": { "$ref": "#/components/schemas/RecAanbeveling" } }
            } } }
        }
      },
      "RecWaarom": {
        "type": "object", "additionalProperties": false, "required": ["item_id", "reasons", "excluded", "excluded_reason"],
        "properties": {
          "item_id": { "type": "string", "format": "uuid" },
          "reasons": { "type": "array", "items": { "$ref": "#/components/schemas/RecReden" } },
          "excluded": { "type": "boolean" },
          "excluded_reason": { "type": "string", "enum": ["not_eligible", "not_interested"], "nullable": true }
        }
      },
      "RecKandidaten": {
        "type": "object", "additionalProperties": false, "required": ["genres", "items"],
        "properties": {
          "genres": { "type": "array", "items": { "type": "object", "additionalProperties": false, "required": ["name_nl", "count"], "properties": { "name_nl": { "type": "string" }, "count": { "type": "integer", "minimum": 1 } } } },
          "items": { "type": "array", "items": { "type": "object", "additionalProperties": false, "required": ["item_id", "item_type"], "properties": { "item_id": { "type": "string", "format": "uuid" }, "item_type": { "type": "string", "enum": ["Movie", "Series"] } } } }
        }
      },
      "RecProfielKeuzes": {
        "type": "object", "additionalProperties": false, "required": ["household_share_mine", "household_use_others", "evaluation_opt_out", "locked_fields"],
        "description": "Voor een kinderprofiel vast: household_* false, evaluation_opt_out true, alles vergrendeld",
        "properties": {
          "household_share_mine": { "type": "boolean" },
          "household_use_others": { "type": "boolean" },
          "evaluation_opt_out": { "type": "boolean" },
          "locked_fields": { "type": "array", "items": { "type": "string" } }
        }
      },
      "RecProfielKeuzesVerzoek": {
        "type": "object", "additionalProperties": false, "description": "userId/user_id worden genegeerd: het profiel komt altijd uit de sessie",
        "properties": {
          "household_share_mine": { "type": "boolean" },
          "household_use_others": { "type": "boolean" },
          "evaluation_opt_out": { "type": "boolean" },
          "userId": { "description": "Wordt genegeerd" },
          "user_id": { "description": "Wordt genegeerd" }
        }
      },
      "RecVergrendelVerzoek": {
        "type": "object", "additionalProperties": false, "description": "Alleen op uit vergrendelen; zonder locked_fields blijven de vergrendelingen staan; true geeft 403 consent_required_from_user",
        "properties": {
          "locked_fields": { "type": "array", "items": { "type": "string", "enum": ["household_share_mine", "household_use_others"] } },
          "household_share_mine": { "type": "boolean" },
          "household_use_others": { "type": "boolean" }
        }
      },
      "ModuleAantallen": {
        "type": "object", "additionalProperties": { "type": "integer", "format": "int64", "minimum": 0 },
        "description": "Aantal rijen per eigen moduletabel, inclusief instellingen."
      },
      "SegmentVak": {
        "type": "object", "additionalProperties": false,
        "required": ["id", "type", "jellyfin_type", "start_ticks", "end_ticks", "start_s", "end_s", "source", "confidence", "status"],
        "properties": {
          "id": {"type": "string", "format": "uuid"},
          "type": {"type": "string", "enum": ["intro", "credits", "recap", "preview", "commercial"]},
          "jellyfin_type": {"type": "string", "enum": ["Intro", "Outro", "Recap", "Preview", "Commercial"]},
          "start_ticks": {"type": "integer"},
          "end_ticks": {"type": "integer"},
          "start_s": {"type": "number"},
          "end_s": {"type": "number"},
          "source": {"type": "string"},
          "confidence": {"type": "number"},
          "status": {"type": "string", "enum": ["published", "review", "shadow"]}
        }
      },
      "SubtitleSpoor": {
        "type": "object", "additionalProperties": false,
        "required": ["track_key", "stream_index", "kind", "language", "language_detected", "language_confidence", "origin", "flags", "source_score", "sync_residual_ms", "sync_verdict"],
        "properties": {
          "track_key": {"type": "string", "pattern": "^(emb:[0-9]+:[^:]+:[^:]+:[0-9]+:[0-9a-f]{12}|ext:[0-9a-f]{64})$", "description": "Stabiele sleutel (plan §10.12); nooit de Jellyfin-index"},
          "stream_index": {"type": "integer", "nullable": true, "description": "Actuele Jellyfin-index, alleen voor weergave"},
          "kind": {"type": "string", "enum": ["text", "image"]},
          "language": {"type": "string"},
          "language_detected": {"type": "string", "nullable": true},
          "language_confidence": {"type": "number", "nullable": true},
          "origin": {"type": "string", "enum": ["ingebed", "extern_media", "jelly_leon_machine", "jelly_leon_sync"]},
          "flags": {"type": "array", "items": {"type": "string", "enum": ["forced", "sdh", "default", "commentary"]}},
          "source_score": {"type": "number", "nullable": true},
          "sync_residual_ms": {"type": "integer", "nullable": true},
          "sync_verdict": {"type": "string", "enum": ["geaccepteerd", "niet_te_synchroniseren", "vermoedelijke_knip", "andere_versie", "niet_gemeten"]}
        }
      },
      "SubtitleItemStatus": {
        "type": "object", "additionalProperties": false,
        "required": ["item_id", "nl_status", "reason_nl", "wait_until", "tracks", "translations", "engine", "mediaguard", "permissions", "updated_at"],
        "properties": {
          "item_id": {"type": "string", "format": "uuid"},
          "nl_status": {"type": "string", "enum": ["menselijk_aanwezig", "machine_gepubliceerd", "te_beoordelen", "in_wachtrij", "wacht_op_mediaguard", "wacht_op_spoorkeuze", "niet_mogelijk", "uit", "geblokkeerd", "onbekend"]},
          "reason_nl": {"type": "string"},
          "wait_until": {"type": "string", "nullable": true},
          "tracks": {"type": "array", "items": {"$ref": "#/components/schemas/SubtitleSpoor"}},
          "translations": {"type": "array", "items": {"$ref": "#/components/schemas/SubtitleVertalingSamenvatting"}, "description": "Een gebruiker ziet alleen gepubliceerde vertalingen; een ondertitelbeheerder alle met een revisie"},
          "engine": {"type": "string", "enum": ["uit", "klaar", "bezig", "degraded", "onbekend"], "description": "onbekend als de motorcontrole zelf faalt"},
          "permissions": {"type": "object", "additionalProperties": false, "required": ["can_request", "can_edit"], "properties": {
            "can_request": {"type": "boolean"}, "can_edit": {"type": "boolean", "description": "Beide waar voor een ondertitelbeheerder of beheerder (niet voor een kind)"}}},
          "mediaguard": {"type": "object", "additionalProperties": false, "required": ["state", "subtitle_source", "searched_at"], "properties": {
            "state": {"type": "string", "enum": ["gekoppeld", "niet_gekoppeld", "sleutel_geweigerd", "onbekend"]},
            "subtitle_source": {"type": "string", "enum": ["bazarr", "opensubtitles", "geen", "onbekend"]},
            "searched_at": {"type": "string", "nullable": true}}},
          "updated_at": {"type": "string"}
        }
      },
      "SceneCue": {
        "type": "object", "additionalProperties": false,
        "required": ["track_key", "language", "start_ms", "end_ms", "text"],
        "properties": {
          "track_key": {"type": "string", "description": "Stabiele spoorsleutel (emb: of ext:), nooit de Jellyfin-index"},
          "language": {"type": "string", "nullable": true},
          "start_ms": {"type": "integer"}, "end_ms": {"type": "integer"},
          "text": {"type": "string", "description": "Letterlijke cuetekst uit een bestaand ondertitelspoor; nooit gegenereerd"}
        }
      },
      "SceneSearch": {
        "type": "object", "additionalProperties": false,
        "required": ["source", "total", "items", "next_cursor"],
        "properties": {
          "source": {"type": "string", "enum": ["ondertitels"], "description": "In P4 alleen ondertiteltekst; spraak en omschrijving wachten op BG-06 (P5)"},
          "total": {"type": "integer", "description": "Aantal zichtbare items met een treffer; verborgen items tellen nooit mee"},
          "items": {"type": "array", "items": {"type": "object", "additionalProperties": false,
            "required": ["item_id", "name", "reason", "hits_total", "hits"],
            "properties": {
              "item_id": {"type": "string", "format": "uuid"}, "name": {"type": "string"},
              "reason": {"type": "string", "enum": ["ondertiteltekst"]},
              "hits_total": {"type": "integer"},
              "hits": {"type": "array", "items": {"$ref": "#/components/schemas/SceneCue"}}}}},
          "next_cursor": {"type": "string", "nullable": true}
        }
      },
      "SceneCues": {
        "type": "object", "additionalProperties": false,
        "required": ["item_id", "name", "state", "cues_total", "cues", "next_cursor"],
        "properties": {
          "item_id": {"type": "string", "format": "uuid"}, "name": {"type": "string"},
          "state": {"type": "string", "enum": ["geindexeerd", "geen_tekstspoor", "nog_niet_geindexeerd"]},
          "cues_total": {"type": "integer"},
          "cues": {"type": "array", "items": {"$ref": "#/components/schemas/SceneCue"}},
          "next_cursor": {"type": "string", "nullable": true}
        }
      },
      "SubtitleCoverage": {
        "type": "object", "additionalProperties": false,
        "required": ["items", "backlog", "media_readonly", "measured_at", "next_cursor"],
        "properties": {
          "items": {"type": "array", "items": {"type": "object", "additionalProperties": false,
            "required": ["library_id", "name", "items_total", "nl_menselijk", "nl_machine", "te_beoordelen", "afgekeurd", "geen_bron", "beeldondertitel", "wacht_op_mg", "wacht_op_spoorkeuze", "andere_versie", "in_wachtrij"],
            "properties": {
              "library_id": {"type": "string", "format": "uuid"}, "name": {"type": "string"}, "items_total": {"type": "integer"},
              "nl_menselijk": {"type": "integer"}, "nl_machine": {"type": "integer"}, "te_beoordelen": {"type": "integer"}, "afgekeurd": {"type": "integer"},
              "geen_bron": {"type": "integer"}, "beeldondertitel": {"type": "integer"}, "wacht_op_mg": {"type": "integer"},
              "wacht_op_spoorkeuze": {"type": "integer"}, "andere_versie": {"type": "integer"}, "in_wachtrij": {"type": "integer"}}}},
          "backlog": {"type": "object", "additionalProperties": false, "required": ["items", "estimate_hours", "label"], "properties": {
            "items": {"type": "integer"}, "estimate_hours": {"type": "number", "nullable": true}, "label": {"type": "string"}}},
          "media_readonly": {"type": "string", "enum": ["alleen_lezen", "schrijfbaar", "onbekend"], "description": "Mountcontrole zonder schrijfpoging (F3.4.2)"},
          "measured_at": {"type": "string"},
          "next_cursor": {"type": "string", "nullable": true}
        }
      },
      "SubtitlePublicatie": {
        "type": "object", "additionalProperties": false,
        "required": ["remembered_selection_policy", "refresh_mode", "frozen", "incident", "counts", "waiting", "published_files"],
        "properties": {
          "remembered_selection_policy": {"type": "string", "enum": ["hold"], "description": "BG-21: niets schrijven in gebruikersgegevens"},
          "refresh_mode": {"type": "string", "enum": ["ValidationOnly"]},
          "frozen": {"type": "boolean", "description": "Stroomonderbreker bij massale wezen (meer dan 5 % of meer dan 50)"},
          "incident": {"type": "string", "nullable": true},
          "counts": {"type": "object", "additionalProperties": {"type": "integer"}},
          "waiting": {"type": "array", "items": {"type": "object", "additionalProperties": false, "required": ["translation_id", "reason"],
            "properties": {"translation_id": {"type": "string", "pattern": "^[0-9a-f]{32}$"}, "reason": {"type": "string", "nullable": true}}}},
          "published_files": {"type": "integer"}
        }
      },
      "SubtitlePublicatieVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["action"],
        "properties": {
          "action": {"type": "string", "enum": ["depublish_all", "release", "unfreeze"]},
          "translation_id": {"type": "string", "pattern": "^[0-9a-f]{32}$", "description": "Alleen bij release"}
        }
      },
      "SubtitleTaakVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["mode"], "description": "F3.5.2 route 2 (S-P5-104): alleen translate van en naar nl",
        "properties": {
          "mode": {"type": "string", "enum": ["translate"]},
          "target_language": {"type": "string", "enum": ["nl"]},
          "source_track_key": {"type": "string", "nullable": true, "maxLength": 512, "description": "null = automatische bronkeuze (extern Engels SRT-bestand)"},
          "priority": {"type": "string", "enum": ["normal", "high"]},
          "skip_human_grace": {"type": "boolean"}
        }
      },
      "SubtitleTaak": {
        "type": "object", "additionalProperties": false, "required": ["job_id", "status", "position", "links"],
        "properties": {
          "job_id": {"type": "string", "format": "uuid"}, "status": {"type": "string", "enum": ["queued"]}, "position": {"type": "integer", "minimum": 0},
          "links": {"type": "object", "additionalProperties": false, "required": ["job"], "properties": {"job": {"type": "string"}}}
        }
      },
      "SubtitleTaakStand": {
        "type": "object", "additionalProperties": false,
        "required": ["job_id", "item_id", "mode", "status", "phase", "progress", "result", "error", "translation"],
        "properties": {
          "job_id": {"type": "string", "format": "uuid"}, "item_id": {"type": "string"}, "mode": {"type": "string", "enum": ["translate"]},
          "status": {"type": "string", "enum": ["queued", "done", "failed"]}, "phase": {"type": "string", "enum": ["translate", "qc"]},
          "progress": {"type": "number", "minimum": 0, "maximum": 1},
          "result": {"type": "object", "additionalProperties": false, "required": ["translation_id", "status"], "properties": {
            "translation_id": {"type": "string", "nullable": true}, "status": {"type": "string", "nullable": true}}},
          "error": {"type": "object", "nullable": true, "additionalProperties": false, "required": ["code", "message"], "properties": {
            "code": {"type": "string"}, "message": {"type": "string", "nullable": true}}},
          "translation": {"$ref": "#/components/schemas/SubtitleVertalingKern"}
        }
      },
      "SubtitleVertalingSamenvatting": {
        "type": "object", "additionalProperties": false, "description": "B03 F3.5.2 TranslationSummary (route 1)",
        "required": ["translation_id", "kind", "status", "source_language", "engine", "model", "revision", "quality_score", "published_track_key", "etag", "updated_at"],
        "properties": {
          "translation_id": {"type": "string", "pattern": "^[0-9a-f]{32}$"}, "kind": {"type": "string", "enum": ["machine"]},
          "status": {"type": "string", "enum": ["te_beoordelen", "gepubliceerd", "afgekeurd", "verborgen", "vervangen_door_menselijk", "opnieuw_controleren", "wees"]},
          "source_language": {"type": "string"}, "engine": {"type": "string", "nullable": true}, "model": {"type": "string", "nullable": true},
          "revision": {"type": "integer", "minimum": 1}, "quality_score": {"type": "number", "minimum": 0, "maximum": 1},
          "published_track_key": {"type": "string", "nullable": true}, "etag": {"type": "string"}, "updated_at": {"type": "string"}
        }
      },
      "SubtitleVertalingKern": {
        "type": "object", "additionalProperties": false, "description": "Eén machinevertaling (S-P5-105, S-P5-106)",
        "required": ["translation_id", "item_id", "target_language", "origin", "revision", "sha256", "model_id", "model_revision", "status", "reason", "quality_score", "job_status", "job_error", "too_long_cues", "etag", "updated_at"],
        "properties": {
              "translation_id": {"type": "string", "pattern": "^[0-9a-f]{32}$"}, "item_id": {"type": "string"}, "target_language": {"type": "string"},
              "origin": {"type": "string", "enum": ["machinevertaling"]}, "revision": {"type": "integer", "minimum": 0}, "sha256": {"type": "string", "nullable": true},
              "model_id": {"type": "string", "nullable": true}, "model_revision": {"type": "string", "nullable": true},
              "status": {"type": "string", "enum": ["concept", "te_beoordelen", "gepubliceerd", "afgekeurd", "verborgen", "vervangen_door_menselijk", "opnieuw_controleren", "wees"], "description": "De beoordeling (B03 F3.5.2; concept = nog geen revisie). AutoPublish staat standaard uit (BG-20)"},
              "reason": {"type": "string", "nullable": true, "description": "Vaste reden van de beoordeling, bijvoorbeeld score_band, auto_publish_uit, kalibratie_niet_toegestaan of een blokkade"},
              "quality_score": {"type": "number", "nullable": true, "minimum": 0, "maximum": 1},
              "job_status": {"type": "string", "enum": ["ingepland", "klaar", "mislukt"]}, "job_error": {"type": "string", "nullable": true},
              "too_long_cues": {"type": "integer", "minimum": 0}, "etag": {"type": "string"}, "updated_at": {"type": "string"}
        }
      },
      "SubtitleVertalingen": {
        "type": "object", "additionalProperties": false, "required": ["items", "next_cursor"],
        "properties": {"items": {"type": "array", "items": {"$ref": "#/components/schemas/SubtitleVertalingKern"}}, "next_cursor": {"type": "string", "nullable": true}}
      },
      "SubtitleVertaling": {
        "type": "object", "additionalProperties": false, "description": "F3.5.2 route 5: met kwaliteitscontrole, kalibratie, revisies en publicatiestand",
        "required": ["translation_id", "item_id", "target_language", "origin", "revision", "sha256", "model_id", "model_revision", "status", "reason", "quality_score", "job_status", "job_error", "too_long_cues", "etag", "updated_at", "qc", "revisions", "publication"],
        "properties": {
              "translation_id": {"type": "string", "pattern": "^[0-9a-f]{32}$"}, "item_id": {"type": "string"}, "target_language": {"type": "string"},
              "origin": {"type": "string", "enum": ["machinevertaling"]}, "revision": {"type": "integer", "minimum": 0}, "sha256": {"type": "string", "nullable": true},
              "model_id": {"type": "string", "nullable": true}, "model_revision": {"type": "string", "nullable": true},
              "status": {"type": "string", "enum": ["concept", "te_beoordelen", "gepubliceerd", "afgekeurd", "verborgen", "vervangen_door_menselijk", "opnieuw_controleren", "wees"], "description": "De beoordeling (B03 F3.5.2; concept = nog geen revisie). AutoPublish staat standaard uit (BG-20)"},
              "reason": {"type": "string", "nullable": true, "description": "Vaste reden van de beoordeling, bijvoorbeeld score_band, auto_publish_uit, kalibratie_niet_toegestaan of een blokkade"},
              "quality_score": {"type": "number", "nullable": true, "minimum": 0, "maximum": 1},
              "job_status": {"type": "string", "enum": ["ingepland", "klaar", "mislukt"]}, "job_error": {"type": "string", "nullable": true},
              "too_long_cues": {"type": "integer", "minimum": 0}, "etag": {"type": "string"}, "updated_at": {"type": "string"},
          "qc": {"type": "object", "nullable": true, "additionalProperties": false, "required": ["score", "blockers", "components", "threshold", "reject_below", "calibration"], "properties": {
            "score": {"type": "number", "minimum": 0, "maximum": 1}, "blockers": {"type": "array", "items": {"type": "string"}},
            "components": {"type": "object", "additionalProperties": {"type": "number"}}, "threshold": {"type": "number"}, "reject_below": {"type": "number"},
            "calibration": {"$ref": "#/components/schemas/SubtitleKalibratie"}}},
          "revisions": {"type": "array", "items": {"type": "object", "additionalProperties": false, "required": ["revision", "kind", "sha256", "quality_score", "created_at"], "properties": {
            "revision": {"type": "integer", "minimum": 1}, "kind": {"type": "string", "enum": ["machine", "correctie", "herstel"]},
            "author": {"type": "string", "nullable": true, "description": "user:<id> of verwijderde gebruiker; alleen voor ondertitelbeheerders en beheerders (ontbreekt anders)"},
            "sha256": {"type": "string"}, "quality_score": {"type": "number", "nullable": true}, "created_at": {"type": "string"}}}},
          "publication": {"type": "object", "additionalProperties": false, "required": ["status", "reason", "published"], "properties": {
            "status": {"type": "string", "nullable": true}, "reason": {"type": "string", "nullable": true}, "published": {"type": "boolean"}}}
        }
      },
      "SubtitleKalibratie": {
        "type": "object", "additionalProperties": false, "required": ["version", "auto_publish_allowed", "text"],
        "properties": {"version": {"type": "string", "nullable": true}, "auto_publish_allowed": {"type": "boolean"},
          "text": {"type": "string", "description": "Letterlijk: AutoPublish mag aan: ja/nee, kalibratie <versie>"}}
      },
      "SubtitleCues": {
        "type": "object", "additionalProperties": false, "required": ["revision", "items", "next_cursor", "etag"],
        "properties": {
          "revision": {"type": "integer", "minimum": 1},
          "items": {"type": "array", "items": {"type": "object", "additionalProperties": false, "required": ["cue_id", "start_ms", "end_ms", "source_text", "text", "cps", "lines", "flags", "from_memory"], "properties": {
            "cue_id": {"type": "string", "pattern": "^c[0-9]{4,6}$"}, "start_ms": {"type": "integer", "minimum": 0}, "end_ms": {"type": "integer", "minimum": 0},
            "source_text": {"type": "string", "nullable": true}, "text": {"type": "string"}, "cps": {"type": "number", "nullable": true}, "lines": {"type": "integer", "minimum": 1},
            "flags": {"type": "array", "items": {"type": "string", "enum": ["lege_cue", "tps_boven_doel", "te_veel_regels", "regel_te_lang", "onvertaald"]}},
            "from_memory": {"type": "boolean", "description": "De cue komt (ongewijzigd) uit het vertaalgeheugen"}}}},
          "next_cursor": {"type": "string", "nullable": true}, "etag": {"type": "string"}
        }
      },
      "SubtitleSrt": {
        "type": "object", "additionalProperties": false, "required": ["translation_id", "revision", "sha256", "srt"],
        "properties": {"translation_id": {"type": "string", "pattern": "^[0-9a-f]{32}$"}, "revision": {"type": "integer", "minimum": 1}, "sha256": {"type": "string"}, "srt": {"type": "string"}}
      },
      "SubtitleCueCorrectie": {
        "type": "object", "additionalProperties": false, "required": ["changes"], "description": "F3.5.2 route 7; tekst buiten de toegestane opmaak wordt platte tekst",
        "properties": {
          "global_offset_ms": {"type": "integer", "minimum": -600000, "maximum": 600000},
          "revision": {"type": "integer", "minimum": 1, "description": "Optioneel; niet de huidige = 409 revision_conflict"},
          "changes": {"type": "array", "maxItems": 500, "items": {"type": "object", "additionalProperties": false, "required": ["cue_id"], "properties": {
            "cue_id": {"type": "string", "pattern": "^c[0-9]{1,6}$"}, "text": {"type": "string", "maxLength": 500}, "start_ms": {"type": "integer", "minimum": 0}, "end_ms": {"type": "integer", "minimum": 0}}}},
          "comment": {"type": "string", "maxLength": 500}
        }
      },
      "SubtitleBeoordeling": {
        "type": "object", "additionalProperties": false, "required": ["decision"], "description": "F3.5.2 route 8; approve keurt goed en publiceert in één stap (422 validation_error met quality_blocked en blockers bij een blokkade of onder de afkeurgrens)",
        "properties": {
          "decision": {"type": "string", "enum": ["approve", "reject", "hide", "restore"]},
          "revision": {"type": "integer", "minimum": 1, "description": "Bij restore de te herstellen revisie; anders optioneel de beoordeelde (409 revision_conflict)"},
          "reason": {"type": "string", "maxLength": 500},
          "selection_shift": {"type": "string", "enum": ["refuse", "accept_stock_behaviour"], "description": "accept_stock_behaviour: alleen beheerder (anders 403) en alleen in de stand hold; die bestaat nog niet (409 not_on_hold)"}
        }
      },
      "SubtitleWoordenlijst": {
        "type": "object", "additionalProperties": false, "required": ["scope", "scope_id", "terms", "suggestions", "revision", "etag"],
        "properties": {
          "scope": {"type": "string", "enum": ["series", "library", "server"]}, "scope_id": {"type": "string"},
          "terms": {"type": "array", "items": {"$ref": "#/components/schemas/SubtitleTerm"}},
          "suggestions": {"type": "array", "items": {"type": "object", "additionalProperties": false, "required": ["source", "target", "mode", "count"], "properties": {
            "source": {"type": "string", "minLength": 1, "maxLength": 100}, "target": {"type": "string", "nullable": true}, "mode": {"type": "string", "enum": ["niet_vertalen"]},
            "count": {"type": "integer", "minimum": 2}}}, "description": "Bronwoorden die beheerders minstens twee keer in een correctie terugzetten; pas toegepast na bevestiging via PUT"},
          "revision": {"type": "integer", "minimum": 0}, "etag": {"type": "string"}
        }
      },
      "SubtitleTerm": {
        "type": "object", "additionalProperties": false, "required": ["source", "target", "mode", "case_sensitive"],
        "properties": {"source": {"type": "string", "minLength": 1, "maxLength": 100}, "target": {"type": "string", "nullable": true, "maxLength": 100},
          "mode": {"type": "string", "enum": ["niet_vertalen", "vaste_vertaling"]}, "case_sensitive": {"type": "boolean"}}
      },
      "SubtitleWoordenlijstVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["terms"],
        "properties": {"terms": {"type": "array", "maxItems": 2000, "items": {"type": "object", "additionalProperties": false, "required": ["source"], "properties": {
          "source": {"type": "string", "minLength": 1, "maxLength": 100}, "target": {"type": "string", "nullable": true, "maxLength": 100},
          "mode": {"type": "string", "enum": ["niet_vertalen", "vaste_vertaling"]}, "case_sensitive": {"type": "boolean"}}}}}
      },
      "SubtitleInstellingen": {
        "type": "object", "additionalProperties": false, "description": "F3.7 (sectie Subtitles), zonder geheim",
        "required": ["translation_enabled", "engine", "engine_url", "engine_model_sha256", "attribution_accepted", "auto_publish", "experimental_llm_route", "min_quality_score", "reject_below_score", "calibration", "etag"],
        "properties": {
          "translation_enabled": {"type": "boolean"}, "engine": {"type": "string", "enum": ["none", "mt_app", "ollama"]}, "engine_url": {"type": "string", "nullable": true},
          "engine_model_sha256": {"type": "string", "nullable": true}, "attribution_accepted": {"type": "boolean"}, "auto_publish": {"type": "boolean"},
          "experimental_llm_route": {"type": "boolean"}, "min_quality_score": {"type": "number"}, "reject_below_score": {"type": "number"},
          "calibration": {"$ref": "#/components/schemas/SubtitleKalibratie"}, "etag": {"type": "string"}
        }
      },
      "SubtitleInstellingenVerzoek": {
        "type": "object", "additionalProperties": false,
        "required": ["translation_enabled", "engine", "engine_url", "engine_model_sha256", "attribution_accepted", "auto_publish", "experimental_llm_route", "min_quality_score", "reject_below_score"],
        "properties": {
          "translation_enabled": {"type": "boolean"}, "engine": {"type": "string", "enum": ["none", "mt_app", "ollama"]},
          "engine_url": {"type": "string", "nullable": true, "maxLength": 256, "description": "Alleen loopback, RFC 1918 of ULA"},
          "engine_model_sha256": {"type": "string", "nullable": true, "pattern": "^[0-9a-f]{64}$"}, "attribution_accepted": {"type": "boolean"},
          "auto_publish": {"type": "boolean", "description": "422 calibration_not_passed zonder kalibratie die het toestaat"}, "experimental_llm_route": {"type": "boolean"},
          "min_quality_score": {"type": "number", "minimum": 0.5, "maximum": 0.95}, "reject_below_score": {"type": "number", "minimum": 0.3, "maximum": 0.95}
        }
      },
      "SubtitleMotor": {
        "type": "object", "additionalProperties": false,
        "required": ["state"], "description": "F3.5.2 route 12 (S-P5-102): het geheim komt nooit terug, alleen secret_set en de laatste 4 tekens. Een gebruiker (ook een ondertitelbeheerder zonder beheerrecht) krijgt alleen state; de beheerder alle velden",
        "properties": {
          "state": {"type": "string", "enum": ["uit", "klaar", "degraded"]},
          "availability": {"type": "string", "enum": ["uit", "beschikbaar", "onbereikbaar", "geweigerd"]},
          "reason": {"type": "string"}, "engine": {"type": "string", "enum": ["mt_app", "ollama", "none"]}, "experimental_llm_route": {"type": "boolean"},
          "url_host": {"type": "string", "nullable": true}, "secret_set": {"type": "boolean"}, "secret_last4": {"type": "string", "nullable": true, "maxLength": 4},
          "models": {"type": "array", "items": {"type": "object", "additionalProperties": false, "required": ["id", "pair", "revision", "artifact_sha256"], "properties": {
            "id": {"type": "string"}, "pair": {"type": "string"}, "revision": {"type": "string", "nullable": true}, "artifact_sha256": {"type": "string", "nullable": true}}}},
          "last_check": {"type": "string"}
        }
      },
      "SubtitleFeedbackVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["rating"], "description": "F3.5.2 route 9: één stem per gebruiker; een nieuwe vervangt de oude",
        "properties": {
          "rating": {"type": "string", "enum": ["goed", "slecht"]},
          "reasons": {"type": "array", "maxItems": 5, "uniqueItems": true, "items": {"type": "string", "enum": ["fout_vertaald", "loopt_niet_gelijk", "te_snel", "namen", "anders"]}}
        }
      },
      "SubtitleFeedback": {
        "type": "object", "additionalProperties": false, "required": ["votes"], "description": "Bij FeedbackReviewThreshold keer slecht gaat een gepubliceerde vertaling één keer terug naar te_beoordelen",
        "properties": {"votes": {"type": "object", "additionalProperties": false, "required": ["goed", "slecht"], "properties": {
          "goed": {"type": "integer", "minimum": 0}, "slecht": {"type": "integer", "minimum": 0}}}}
      },
      "SubtitleMotorGeheim": {
        "type": "object", "additionalProperties": false, "required": ["secret"],
        "properties": {"secret": {"type": "string", "minLength": 16, "maxLength": 512, "description": "Alleen schrijven; zichtbare ASCII-tekens"}}
      },
      "LiveTvOpnameVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["title", "channel_id", "tuner_id", "start", "end"],
        "properties": {
          "title": {"type": "string", "minLength": 1, "maxLength": 200},
          "channel_id": {"type": "string", "minLength": 1, "maxLength": 64},
          "tuner_id": {"type": "string", "minLength": 1, "maxLength": 64},
          "start": {"type": "string", "format": "date-time"},
          "end": {"type": "string", "format": "date-time", "description": "Na de start, hooguit 24 uur later, niet in het verleden"},
          "transcode": {"type": "boolean", "description": "Waar als de opname over een GPU-lane transcodeert"}
        }
      },
      "LiveTvOverlapVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["title", "channel_id", "tuner_id", "start", "end"],
        "properties": {
          "title": {"type": "string", "minLength": 1, "maxLength": 200},
          "channel_id": {"type": "string", "minLength": 1, "maxLength": 64},
          "tuner_id": {"type": "string", "minLength": 1, "maxLength": 64},
          "start": {"type": "string", "format": "date-time"},
          "end": {"type": "string", "format": "date-time", "description": "Na de start, hooguit 24 uur later, niet in het verleden"},
          "transcode": {"type": "boolean", "description": "Waar als de opname over een GPU-lane transcodeert"},
          "exclude_timer_id": {"type": "string", "maxLength": 64, "description": "Id van een bestaande upstream-timer of plugin-opname die niet met zichzelf mag conflicteren (bewerken)"}
        }
      },
      "LiveTvOverlapConflict": {
        "type": "object", "additionalProperties": false, "required": ["id", "title", "channel_id", "tuner_id", "start", "end", "transcode", "status", "source"],
        "properties": {
          "id": {"type": "string", "description": "UUID van een plugin-opname of het id van een upstream-timer"},
          "title": {"type": "string"}, "channel_id": {"type": "string"},
          "tuner_id": {"type": "string", "nullable": true, "description": "Null bij een upstream-timer (heeft geen plugin-tuner)"},
          "start": {"type": "string", "format": "date-time", "description": "Bij een upstream-timer inclusief pre-padding"},
          "end": {"type": "string", "format": "date-time", "description": "Bij een upstream-timer inclusief post-padding"},
          "transcode": {"type": "boolean"},
          "status": {"type": "string", "enum": ["gepland", "bezig"]},
          "source": {"type": "string", "enum": ["plugin", "upstream_timer"]}
        }
      },
      "LiveTvOpname": {
        "type": "object", "additionalProperties": false, "required": ["id", "title", "channel_id", "tuner_id", "start", "end", "transcode", "status"],
        "properties": {
          "id": {"type": "string", "format": "uuid"},
          "title": {"type": "string"}, "channel_id": {"type": "string"}, "tuner_id": {"type": "string"},
          "start": {"type": "string", "format": "date-time"}, "end": {"type": "string", "format": "date-time"},
          "transcode": {"type": "boolean"},
          "status": {"type": "string", "enum": ["gepland", "bezig", "voltooid", "mislukt", "gestopt", "vervallen"]}
        }
      },
      "LiveTvOpnamen": {
        "type": "object", "additionalProperties": false, "required": ["items"],
        "properties": {"items": {"type": "array", "items": {"$ref": "#/components/schemas/LiveTvOpname"}}}
      },
      "LiveTvOverlap": {
        "type": "object", "additionalProperties": false, "required": ["overlap", "conflicts", "constraints"],
        "properties": {
          "overlap": {"type": "boolean"},
          "conflicts": {"type": "array", "items": {"$ref": "#/components/schemas/LiveTvOverlapConflict"}},
          "constraints": {"type": "array", "items": {"type": "object", "additionalProperties": false, "required": ["code", "tuner_id", "max"],
            "properties": {"code": {"type": "string", "enum": ["tuner_capacity", "gpu_lane_capacity"]}, "tuner_id": {"type": "string"},
              "max": {"type": "integer", "description": "Capaciteit van de tuner; bij upstream-timers de som van max_concurrent over alle tuners"}}}}
        }
      },
      "LiveTvTuner": {
        "type": "object", "additionalProperties": false, "required": ["id", "max_concurrent"],
        "properties": {
          "id": {"type": "string", "minLength": 1, "maxLength": 64},
          "max_concurrent": {"type": "integer", "minimum": 1, "maximum": 16},
          "url": {"type": "string", "nullable": true, "maxLength": 300, "description": "http(s) zonder inloggegevens; nooit loopback of link-local. De plugin haalt dit adres nooit zelf op."}
        }
      },
      "LiveTvInstellingen": {
        "type": "object", "additionalProperties": false, "required": ["quota_mb", "min_free_mb", "retention_days", "gpu_lane_slots", "tuners"],
        "properties": {
          "recording_path": {"type": "string", "nullable": true, "maxLength": 1024, "description": "Eigen schrijfbare map; in, onder of boven een mediamap is 422 (in_media_folder, contains_media_folder)"},
          "quota_mb": {"type": "integer", "minimum": 1, "maximum": 10000000},
          "min_free_mb": {"type": "integer", "minimum": 0, "maximum": 1000000},
          "retention_days": {"type": "integer", "minimum": 1, "maximum": 3650},
          "gpu_lane_slots": {"type": "integer", "minimum": 0, "maximum": 16},
          "tuners": {"type": "array", "maxItems": 32, "items": {"$ref": "#/components/schemas/LiveTvTuner"}},
          "guide_url": {"type": "string", "nullable": true, "maxLength": 300}
        }
      },
      "LiveTvStatus": {
        "type": "object", "additionalProperties": false,
        "required": ["module", "observed_at", "recordings", "recording_path_configured", "tuners", "gpu_lane_slots", "guide"],
        "properties": {
          "module": {"type": "string"}, "observed_at": {"type": "string", "format": "date-time"},
          "recordings": {"type": "object", "additionalProperties": {"type": "integer"}},
          "recording_path_configured": {"type": "boolean"}, "tuners": {"type": "integer"}, "gpu_lane_slots": {"type": "integer"},
          "guide": {"type": "object", "additionalProperties": false, "required": ["source", "configured"], "properties": {"source": {"type": "string"}, "configured": {"type": "boolean"}}}
        }
      },
      "LiveTvOpruim": {
        "type": "object", "additionalProperties": false, "required": ["expired", "refused"],
        "properties": {"expired": {"type": "integer"}, "refused": {"type": "integer"}}
      },
      "MetadataKoppeling": {
        "type": "object", "additionalProperties": false,
        "required": ["season", "episode", "absolute"],
        "properties": {
          "season": {"type": "integer", "nullable": true, "minimum": 0, "maximum": 99999},
          "episode": {"type": "integer", "nullable": true, "minimum": 1, "maximum": 99999},
          "absolute": {"type": "integer", "nullable": true, "minimum": 1, "maximum": 99999}
        }
      },
      "MetadataItem": {
        "type": "object", "additionalProperties": false,
        "required": ["item_id", "kind", "section", "external_ids", "episode", "corrections", "conflicts"],
        "properties": {
          "item_id": {"type": "string", "format": "uuid"},
          "kind": {"type": "string", "enum": ["movie", "series", "episode"]},
          "section": {"type": "string", "nullable": true, "enum": ["anime", "movies", "series", null], "description": "Bibliotheeksectie van de anime-overlay (B03-002); een aflevering volgt haar serie"},
          "external_ids": {"type": "array", "items": {"type": "object", "additionalProperties": false,
            "required": ["provider", "value", "observed", "version", "confidence", "source", "observed_at"],
            "properties": {
              "provider": {"type": "string"}, "value": {"type": "string", "description": "Geldende waarde: de correctie, anders de laatste waarneming"},
              "observed": {"type": "string", "nullable": true, "description": "Laatste waarneming van de server"},
              "version": {"type": "integer", "description": "Versie van de waarneming; 0 = alleen een correctie"},
              "confidence": {"type": "number", "minimum": 0, "maximum": 1},
              "source": {"type": "string", "enum": ["server", "beheerder"]},
              "observed_at": {"type": "string", "nullable": true}}}},
          "episode": {"type": "object", "nullable": true, "additionalProperties": false,
            "required": ["season", "episode", "absolute", "observed", "order", "version", "confidence", "source", "observed_at"],
            "properties": {
              "season": {"type": "integer", "nullable": true}, "episode": {"type": "integer", "nullable": true}, "absolute": {"type": "integer", "nullable": true},
              "observed": {"allOf": [{"$ref": "#/components/schemas/MetadataKoppeling"}], "nullable": true},
              "order": {"type": "string", "nullable": true, "description": "Afleveringsvolgorde van de serie (bv. aired, dvd, absolute)"},
              "version": {"type": "integer"}, "confidence": {"type": "number", "minimum": 0, "maximum": 1},
              "source": {"type": "string", "enum": ["server", "beheerder"]}, "observed_at": {"type": "string", "nullable": true}}},
          "corrections": {"type": "array", "items": {"type": "object", "additionalProperties": false,
            "required": ["field", "value", "reason", "created_at"],
            "properties": {"field": {"type": "string"}, "value": {}, "reason": {"type": "string"}, "created_at": {"type": "string"}}}},
          "conflicts": {"type": "array", "items": {"$ref": "#/components/schemas/MetadataConflict"}}
        }
      },
      "MetadataSectie": {
        "type": "object", "additionalProperties": false,
        "required": ["section", "items", "next_cursor"],
        "properties": {
          "section": {"type": "string", "enum": ["anime", "movies", "series"]},
          "items": {"type": "array", "items": {"type": "object", "additionalProperties": false,
            "required": ["item_id", "kind", "name", "external_ids"],
            "properties": {
              "item_id": {"type": "string", "format": "uuid"},
              "kind": {"type": "string", "enum": ["movie", "series"]},
              "name": {"type": "string", "nullable": true},
              "external_ids": {"type": "object", "additionalProperties": {"type": "string"}, "description": "Provider naar geldende ID: de correctie van de beheerder, anders die van de server"}}}},
          "next_cursor": {"type": "string", "nullable": true}
        }
      },
      "MetadataConflict": {
        "type": "object", "additionalProperties": false,
        "required": ["id", "item_id", "field", "observed", "current", "status", "created_at", "resolved_at", "decision"],
        "properties": {
          "id": {"type": "string"}, "item_id": {"type": "string", "format": "uuid"},
          "field": {"type": "string", "description": "episode of provider:<Naam>"},
          "observed": {"description": "Waarneming van de server (tekst of MetadataKoppeling)"},
          "current": {"description": "Geldende waarde op het moment van het conflict (correctie of vorige waarneming)"},
          "status": {"type": "string", "enum": ["open", "resolved"]},
          "created_at": {"type": "string"}, "resolved_at": {"type": "string", "nullable": true},
          "decision": {"type": "string", "nullable": true, "enum": ["keep_correction", "accept_observed", "correctie", null]}
        }
      },
      "MetadataConflicten": {
        "type": "object", "additionalProperties": false,
        "required": ["items", "next_cursor"],
        "properties": {
          "items": {"type": "array", "items": {"$ref": "#/components/schemas/MetadataConflict"}},
          "next_cursor": {"type": "string", "nullable": true}
        }
      },
      "MetadataCorrectieVerzoek": {
        "type": "object", "additionalProperties": false,
        "required": ["field", "reason"],
        "properties": {
          "field": {"type": "string", "maxLength": 64, "description": "episode of provider:<Naam> (letters en cijfers)"},
          "value": {"nullable": true, "description": "Bij episode een MetadataKoppeling, bij een provider een ID van 1 tot 128 tekens; weg of null wist de correctie"},
          "reason": {"type": "string", "minLength": 1, "maxLength": 500}
        }
      },
      "MetadataConflictBesluit": {
        "type": "object", "additionalProperties": false,
        "required": ["decision"],
        "properties": {
          "decision": {"type": "string", "enum": ["keep_correction", "accept_observed"]}
        }
      },
      "SegmentView": {
        "type": "object", "additionalProperties": false,
        "required": ["item_id", "media_source_id", "duration_s", "view", "publication", "analysis_state", "segments", "protected", "etag"],
        "properties": {
          "item_id": {"type": "string", "format": "uuid"},
          "media_source_id": {"type": "string", "format": "uuid"},
          "duration_s": {"type": "number"},
          "view": {"type": "string", "enum": ["candidate", "published"]},
          "publication": {"type": "string", "enum": ["disabled", "shadow", "published"]},
          "analysis_state": {"type": "string", "enum": ["ok", "pending", "realign_needed"]},
          "segments": {"type": "array", "items": {"$ref": "#/components/schemas/SegmentVak"}},
          "protected": {"type": "array", "items": {"type": "object"}},
          "etag": {"type": "string"},
          "recurring_unclassified": {"type": "array", "items": {"type": "object"}},
          "evidence": {"type": "object"}
        }
      },
      "SegmentPublicatieVerzoek": {
        "type": "object", "additionalProperties": false,
        "required": ["library_id", "mode", "dry_run"],
        "properties": {
          "library_id": {"type": "string", "format": "uuid"},
          "series_id": {"type": "string", "format": "uuid", "nullable": true},
          "mode": {"type": "string", "enum": ["disabled", "shadow", "published"]},
          "override_reason": {"type": "string", "nullable": true, "maxLength": 500},
          "dry_run": {"type": "boolean"},
          "preview_hash": {"type": "string", "pattern": "^[0-9a-f]{64}$", "nullable": true}
        }
      },
      "SegmentPublicatie": {
        "type": "object", "additionalProperties": false,
        "required": ["mode"],
        "properties": {
          "mode": {"type": "string", "enum": ["disabled", "shadow", "published"]},
          "qc": {"type": "object", "additionalProperties": false, "required": ["required", "confirmed"], "properties": {"required": {"type": "integer"}, "confirmed": {"type": "integer"}}},
          "would_create": {"type": "integer"},
          "would_delete": {"type": "integer"},
          "preview_hash": {"type": "string", "pattern": "^[0-9a-f]{64}$"},
          "created": {"type": "integer"},
          "deleted": {"type": "integer"}
        }
      },
      "SegmentInstellingen": {
        "type": "object", "additionalProperties": false, "required": ["outro_eof_guard_seconds"],
        "properties": {"outro_eof_guard_seconds": {"type": "number", "minimum": 0, "maximum": 5}}
      },
      "SegmentWezen": {
        "type": "object", "additionalProperties": false,
        "required": ["count", "by_reason", "frozen", "frozen_since"],
        "properties": {
          "count": {"type": "integer"},
          "by_reason": {"type": "object", "additionalProperties": false, "required": ["missing_item"], "properties": {"missing_item": {"type": "integer"}}},
          "frozen": {"type": "boolean"},
          "frozen_since": {"type": "string", "nullable": true}
        }
      },
      "SegmentStatus": {
        "type": "object", "additionalProperties": false,
        "required": ["provider", "libraries", "mount", "health", "reason", "orphans"],
        "properties": {
          "provider": {"type": "object", "additionalProperties": false, "required": ["name", "registered"], "properties": {"name": {"type": "string"}, "registered": {"type": "boolean"}}},
          "libraries": {"type": "array", "items": {"type": "object"}},
          "mount": {"type": "object", "additionalProperties": false, "required": ["read_only"], "properties": {"read_only": {"type": "boolean"}}},
          "health": {"type": "string", "enum": ["healthy", "unknown", "degraded", "down"]},
          "reason": {"type": "string"},
          "orphans": {"$ref": "#/components/schemas/SegmentWezen"},
          "budget": {"type": "object"},
          "pause_reason": {"type": "string", "nullable": true, "description": "Waarom de beeldpas nu niet mag (vast woord), bijvoorbeeld mg_auth_missing"},
          "backlog": {"type": "object", "additionalProperties": false, "required": ["items", "estimate_days", "soort"], "properties": {"items": {"type": "integer", "nullable": true, "minimum": 0}, "estimate_days": {"type": "number", "nullable": true, "minimum": 0}, "soort": {"type": "string", "enum": ["schatting"]}}},
          "mediaguard": {"type": "object", "additionalProperties": false, "required": ["state"], "properties": {"state": {"type": "string", "enum": ["ok", "wrong_role", "unknown"]}}},
          "local_ai": {"type": "object"}
        }
      },
      "SegmentExportVak": {
        "type": "object", "additionalProperties": false,
        "required": ["type", "start", "einde", "bron", "zekerheid"],
        "properties": {
          "type": {"type": "string", "enum": ["Intro", "Outro", "Recap", "Preview", "Commercial"]},
          "start": {"type": "integer"},
          "einde": {"type": "integer"},
          "bron": {"type": "string"},
          "zekerheid": {"type": "number"}
        }
      },
      "SegmentExportItem": {
        "type": "object", "additionalProperties": false,
        "required": ["item_id", "bibliotheek", "duur", "mtime", "kandidaten"],
        "properties": {
          "item_id": {"type": "string", "format": "uuid"},
          "bibliotheek": {"type": "string", "format": "uuid"},
          "serie": {"type": "string", "format": "uuid", "nullable": true},
          "seizoen": {"type": "integer", "nullable": true},
          "aflevering": {"type": "integer", "nullable": true},
          "duur": {"type": "integer"},
          "mtime": {"type": "integer"},
          "herkomst": {"type": "string", "pattern": "^[0-9a-f]{64}$", "nullable": true},
          "kandidaten": {"type": "array", "items": {"$ref": "#/components/schemas/SegmentExportVak"}},
          "bevestigd": {"type": "boolean"},
          "wees": {"type": "boolean"},
          "heruitlijnen": {"type": "boolean"},
          "afgewezen": {"type": "array", "description": "Door een mens afgewezen detecties (onderdrukking); ontbreekt zonder afwijzing",
            "items": {"$ref": "#/components/schemas/SegmentExportVak"}}
        }
      },
      "SegmentBundel": {
        "type": "object", "additionalProperties": false,
        "required": ["schema_version", "export_id", "items"],
        "properties": {
          "schema_version": {"type": "integer", "enum": [1]},
          "export_id": {"type": "string", "format": "uuid"},
          "items": {"type": "array", "items": {"$ref": "#/components/schemas/SegmentExportItem"}}
        }
      },
      "SegmentImportVoorbeeld": {
        "type": "object", "additionalProperties": false,
        "required": ["preview_hash", "counts", "conflicts", "expires_at"],
        "properties": {
          "preview_hash": {"type": "string", "pattern": "^[0-9a-f]{64}$"},
          "counts": {"type": "object", "additionalProperties": false, "required": ["items"], "properties": {"items": {"type": "integer"}}},
          "conflicts": {"type": "array", "items": {"type": "string", "format": "uuid"}},
          "expires_at": {"type": "string", "format": "date-time"}
        }
      },
      "SegmentHash": {
        "type": "object", "additionalProperties": false,
        "required": ["preview_hash"],
        "properties": {
          "preview_hash": {"type": "string", "pattern": "^[0-9a-f]{64}$"}
        }
      },
      "SegmentImportResultaat": {
        "type": "object", "additionalProperties": false,
        "required": ["applied"],
        "properties": {
          "applied": {"type": "object", "additionalProperties": false, "required": ["items"], "properties": {"items": {"type": "integer"}}}
        }
      },
      "SegmentOpruimVerzoek": {
        "type": "object", "additionalProperties": false,
        "required": ["export_id", "dry_run"],
        "properties": {
          "export_id": {"type": "string", "format": "uuid"},
          "dry_run": {"type": "boolean"},
          "preview_hash": {"type": "string", "pattern": "^[0-9a-f]{64}$", "nullable": true}
        }
      },
      "SegmentOpruiming": {
        "type": "object", "additionalProperties": false,
        "required": [],
        "properties": {
          "would_delete": {"type": "integer"},
          "preview_hash": {"type": "string", "pattern": "^[0-9a-f]{64}$"},
          "deleted": {"type": "integer"}
        }
      },
      "SegmentReden": {
        "type": "object", "additionalProperties": false,
        "required": ["reason"],
        "properties": {
          "reason": {"type": "string", "maxLength": 500, "minLength": 1}
        }
      },
      "SegmentFamilie": {
        "type": "object", "additionalProperties": false,
        "required": ["family_id", "series_id", "role", "label", "effective", "members", "etag"],
        "properties": {
          "family_id": {"type": "string", "pattern": "^[0-9a-f]{32}$"},
          "series_id": {"type": "string", "format": "uuid"},
          "role": {"type": "string", "enum": ["intro", "credits", "recap", "preview", "recurring"]},
          "label": {"type": "string", "nullable": true, "enum": ["intro", "credits", "recap", "preview", "commercial", "recurring", "ignore", null]},
          "effective": {"type": "string", "enum": ["intro", "credits", "recap", "preview", "commercial", "recurring", "ignore"]},
          "members": {"type": "array", "items": {"type": "object", "additionalProperties": false, "required": ["item_id", "start_ticks", "end_ticks"], "properties": {"item_id": {"type": "string", "format": "uuid"}, "start_ticks": {"type": "integer"}, "end_ticks": {"type": "integer"}}}},
          "etag": {"type": "string"},
          "affected_items": {"type": "integer"}
        }
      },
      "SegmentFamilies": {
        "type": "object", "additionalProperties": false, "required": ["families"],
        "properties": {"families": {"type": "array", "items": {"$ref": "#/components/schemas/SegmentFamilie"}}}
      },
      "SegmentFamilieVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["label"],
        "properties": {"label": {"type": "string", "enum": ["intro", "credits", "recap", "preview", "commercial", "recurring", "ignore"]}}
      },
      "SegmentCorrectieVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["op"], "description": "B03-075 route 2: één bewerking; scope variant geeft een bevestigde grens door aan de variant volgens AutoPropagateConfirmed (S-G4-40)",
        "properties": {
          "op": {"type": "string", "enum": ["confirm", "reject", "adjust", "add", "delete", "retype", "mark_protected", "unmark_protected"]},
          "segment_id": {"type": "string", "format": "uuid", "nullable": true},
          "type": {"type": "string", "nullable": true, "enum": ["intro", "recap", "credits", "preview", "commercial", null]},
          "start_s": {"type": "number", "minimum": 0, "maximum": 1000000, "nullable": true},
          "end_s": {"type": "number", "minimum": 0, "maximum": 1000000, "nullable": true},
          "protected_kind": {"type": "string", "nullable": true, "enum": ["post_credit", "mid_credit", null]},
          "scope": {"type": "string", "enum": ["item", "variant"]},
          "note": {"type": "string", "nullable": true, "maxLength": 500, "minLength": 1}
        }
      },
      "SegmentCorrectieResultaat": {
        "type": "object", "additionalProperties": false, "required": ["correction_id", "etag", "segments", "propagation"],
        "properties": {
          "correction_id": {"type": "string", "format": "uuid"},
          "etag": {"type": "string"},
          "segments": {"$ref": "#/components/schemas/SegmentView"},
          "propagation": {"type": "object", "additionalProperties": false, "required": ["mode", "proposed", "applied"], "properties": {"mode": {"type": "string", "enum": ["propose", "apply", "off"]}, "proposed": {"type": "integer"}, "applied": {"type": "integer"}}}
        }
      },
      "SegmentAnalyseVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["scope", "mode"],
        "properties": {
          "scope": {"type": "object", "additionalProperties": false, "required": ["kind", "id"],
            "properties": {"kind": {"type": "string", "enum": ["item", "season", "series", "library"]}, "id": {"type": "string", "format": "uuid"}}},
          "mode": {"type": "string", "enum": ["incremental", "rederive"], "description": "rederive herberekent alleen afgeleide gegevens, nooit menselijke"}
        }
      },
      "SegmentAnalyseTaakId": {
        "type": "object", "additionalProperties": false, "required": ["job_id", "queued_items"],
        "properties": {"job_id": {"type": "string", "format": "uuid"}, "queued_items": {"type": "integer", "minimum": 0}}
      },
      "SegmentAnalyseTaak": {
        "type": "object", "additionalProperties": false, "required": ["job_id", "state", "mode", "paused_reason", "progress", "errors"],
        "properties": {
          "job_id": {"type": "string", "format": "uuid"},
          "state": {"type": "string", "enum": ["queued", "running", "paused", "done", "failed"]},
          "mode": {"type": "string", "enum": ["incremental", "rederive"]},
          "paused_reason": {"type": "string", "nullable": true, "enum": ["live_session", "mg_encoding", "emergency_stop", "budget", "mg_auth_missing", "mount_writable", null]},
          "progress": {"type": "object", "additionalProperties": false, "required": ["done", "total"], "properties": {"done": {"type": "integer"}, "total": {"type": "integer"}}},
          "errors": {"type": "array", "items": {"type": "string"}}
        }
      },
      "SegmentKwaliteitType": {
        "type": "object", "additionalProperties": false,
        "required": ["published", "confirmed", "corrected", "rejected", "reports", "median_abs_correction_s"],
        "properties": {
          "published": {"type": "integer"}, "confirmed": {"type": "integer"}, "corrected": {"type": "integer"}, "rejected": {"type": "integer"},
          "reports": {"type": "integer"}, "median_abs_correction_s": {"type": "number", "nullable": true}
        }
      },
      "SegmentKwaliteit": {
        "type": "object", "additionalProperties": false, "required": ["by_type", "reports_unassigned", "postcredit_guards_applied"],
        "properties": {
          "by_type": {"type": "object", "additionalProperties": false, "required": ["intro", "recap", "credits", "preview", "commercial"],
            "properties": {
              "intro": {"$ref": "#/components/schemas/SegmentKwaliteitType"}, "recap": {"$ref": "#/components/schemas/SegmentKwaliteitType"},
              "credits": {"$ref": "#/components/schemas/SegmentKwaliteitType"}, "preview": {"$ref": "#/components/schemas/SegmentKwaliteitType"},
              "commercial": {"$ref": "#/components/schemas/SegmentKwaliteitType"}}},
          "reports_unassigned": {"type": "integer"},
          "postcredit_guards_applied": {"type": "integer"}
        }
      },
      "SegmentStand": {
        "type": "object", "additionalProperties": false, "required": ["segments", "protected"],
        "properties": {
          "segments": {"type": "array", "items": {"$ref": "#/components/schemas/SegmentVak"}},
          "protected": {"type": "array", "items": {"type": "object", "additionalProperties": false, "required": ["start_ticks", "end_ticks"], "properties": {"start_ticks": {"type": "integer"}, "end_ticks": {"type": "integer"}}}}
        }
      },
      "SegmentGeschiedenis": {
        "type": "object", "additionalProperties": false, "required": ["items", "next_cursor"],
        "properties": {
          "items": {"type": "array", "items": {
            "type": "object", "additionalProperties": false, "required": ["correction_id", "op", "before", "after", "created_at", "undone_by", "undoes"],
            "properties": {
              "correction_id": {"type": "string", "format": "uuid"},
              "op": {"type": "string", "enum": ["confirm", "reject", "adjust", "add", "delete", "retype", "mark_protected", "unmark_protected", "undo"]},
              "before": {"$ref": "#/components/schemas/SegmentStand"},
              "after": {"$ref": "#/components/schemas/SegmentStand"},
              "author": {"type": "string", "description": "Alleen voor een beheerder; na verwijderen van het account een pseudoniem (deleted:…)"},
              "created_at": {"type": "string", "format": "date-time"},
              "undone_by": {"type": "string", "format": "uuid", "nullable": true},
              "undoes": {"type": "string", "format": "uuid", "nullable": true}
            }}},
          "next_cursor": {"type": "string", "nullable": true}
        }
      },
      "SegmentMeldingVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["kind", "position_s"],
        "properties": {
          "kind": {"type": "string", "enum": ["wrong_start", "wrong_end", "not_a_segment", "missing", "skipped_content"]},
          "segment_id": {"type": "string", "format": "uuid", "nullable": true},
          "position_s": {"type": "number", "minimum": 0, "maximum": 1000000}
        }
      },
      "SegmentMeldingOntvangen": {"type": "object", "additionalProperties": false, "required": ["report_id"], "properties": {"report_id": {"type": "string", "format": "uuid"}}},
      "SegmentReviewLijst": {
        "type": "object", "additionalProperties": false, "required": ["items", "next_cursor"],
        "properties": {
          "items": {"type": "array", "items": {
            "type": "object", "additionalProperties": false, "required": ["item_id", "series_id", "season", "episode", "reason", "summary", "created_at"],
            "properties": {
              "item_id": {"type": "string", "format": "uuid"},
              "series_id": {"type": "string", "format": "uuid", "nullable": true},
              "season": {"type": "integer", "nullable": true},
              "episode": {"type": "integer", "nullable": true},
              "reason": {"type": "string", "enum": ["low_confidence", "conflict", "report", "realign_failed", "qc_sample", "propagation"]},
              "summary": {"type": "string"},
              "created_at": {"type": "string", "format": "date-time", "nullable": true}
            }}},
          "next_cursor": {"type": "string", "nullable": true}
        }
      },
      "SegmentVoorkeur": {
        "type": "object", "additionalProperties": false, "required": ["user", "etag", "actions", "updated_at"],
        "properties": {
          "user": {"type": "string", "enum": ["me"]},
          "etag": {"type": "string"},
          "actions": {"$ref": "#/components/schemas/SegmentVoorkeurActies"},
          "updated_at": {"type": "string", "format": "date-time", "nullable": true}
        }
      },
      "SegmentVoorkeurActies": {
        "type": "object", "additionalProperties": false, "description": "Per segmenttype; een kinderprofiel mag geen skip kiezen (403 kid_profile)",
        "properties": {
          "intro": {"type": "string", "enum": ["ask", "skip", "none", "default"]},
          "recap": {"type": "string", "enum": ["ask", "skip", "none", "default"]},
          "credits": {"type": "string", "enum": ["ask", "skip", "none", "default"]},
          "preview": {"type": "string", "enum": ["ask", "skip", "none", "default"]},
          "commercial": {"type": "string", "enum": ["ask", "skip", "none", "default"]}
        }
      },
      "SegmentVoorkeurVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["actions"], "description": "Ontbrekende typen worden default; alleen de eigen gebruiker uit de sessie",
        "properties": {"actions": {"$ref": "#/components/schemas/SegmentVoorkeurActies"}}
      },
      "SegmentOntdooid": {"type": "object", "additionalProperties": false, "required": ["frozen"], "properties": {"frozen": {"type": "boolean"}}},
      "Combinatie": {
        "type": "object", "additionalProperties": false, "description": "Combinatiesleutel (F5.5.1): alleen formaatkenmerken, geen titel, pad of ID",
        "properties": {
          "container": {"type": "string", "nullable": true}, "video_codec": {"type": "string", "nullable": true}, "video_profile": {"type": "string", "nullable": true},
          "video_range": {"type": "string", "nullable": true, "enum": ["SDR", "HDR10", "HDR10Plus", "HLG", "DOVI", "DOVIWithHDR10", "DOVIWithHLG", "DOVIWithSDR", "DOVIWithEL", "unknown", null]},
          "dv_profile": {"type": "integer", "nullable": true}, "audio_codec": {"type": "string", "nullable": true},
          "audio_channels": {"type": "integer", "minimum": 1, "maximum": 16, "nullable": true}, "subtitle_format": {"type": "string", "nullable": true},
          "max_height": {"type": "integer", "nullable": true}
        }
      },
      "AfspeelGroep": {
        "type": "object", "additionalProperties": false, "required": ["key", "starts", "direct_play_ok", "direct_stream", "transcode", "failed", "hw_share", "avg_first_frame_ms"],
        "properties": {
          "key": {"type": "string"}, "starts": {"type": "integer", "minimum": 0}, "direct_play_ok": {"type": "integer", "minimum": 0},
          "direct_stream": {"type": "integer", "minimum": 0}, "transcode": {"type": "integer", "minimum": 0}, "failed": {"type": "integer", "minimum": 0},
          "hw_share": {"type": "number", "nullable": true}, "avg_first_frame_ms": {"type": "integer", "nullable": true}
        }
      },
      "ClientRol": {"type": "string", "enum": ["jelly_leon_web", "jelly_leon_app", "official_app_serverweb", "stock_native", "unknown"], "description": "De ene definitie van clientrollen (F5.3.3); onbekend telt als stock"},
      "Advies": {
        "type": "object", "additionalProperties": false, "required": ["device_id", "advice_version", "advice_active", "role", "rules", "options", "probe_requested", "server_correction"],
        "description": "Profieladvies (E1) met de geleerde regels (B03-066). Geen advies voor stock-native en onbekend, en voor een officiële app alleen na opt-in. De rol uit de laatste probe weegt; een gemelde rol telt alleen als die niet ruimer is.",
        "properties": {
          "device_id": {"type": "string", "pattern": "^o_[0-9a-f]{32}$"}, "advice_version": {"type": "integer", "minimum": 0}, "advice_active": {"type": "boolean"},
          "role": {"$ref": "#/components/schemas/ClientRol"}, "rules": {"type": "array", "items": {"$ref": "#/components/schemas/Regel"}},
          "options": {"$ref": "#/components/schemas/RegelOpties"}, "probe_requested": {"type": "boolean"}, "server_correction": {"type": "boolean", "enum": [false]}
        }
      },
      "RegelOpties": {
        "type": "object", "additionalProperties": false, "description": "Alleen bestaande browserDeviceProfile-opties",
        "properties": {
          "supportsHdr10": {"type": "boolean"}, "supportsHlg": {"type": "boolean"}, "supportsDolbyVision": {"type": "boolean"}, "supportsDts": {"type": "boolean"},
          "supportsTrueHd": {"type": "boolean"}, "enablePgsRender": {"type": "boolean"}, "maxAudioChannels": {"type": "integer", "minimum": 1, "maximum": 16}
        }
      },
      "Regel": {
        "type": "object", "additionalProperties": false, "required": ["rule_id", "kind", "scope", "effect", "state", "source", "evidence_count", "decided_role", "decided_at", "etag"],
        "description": "Geleerde regel (F5.5.1 Rule, B03-066). Beperkend: alleen uit, deny of een extra voorwaarde. Verruimend: alleen actief na probe, gelukte testsessie en menselijke bevestiging.",
        "properties": {
          "rule_id": {"type": "string", "pattern": "^r_[0-9a-f]{32}$"}, "kind": {"type": "string", "enum": ["restrict", "enable"]},
          "scope": {"$ref": "#/components/schemas/Combinatie"},
          "effect": {"type": "object", "additionalProperties": false, "properties": {
            "direct_play": {"type": "string", "enum": ["deny", "allow"]}, "prefer": {"type": "string", "enum": ["remux", "audio_transcode", "video_transcode"]},
            "options": {"$ref": "#/components/schemas/RegelOpties"},
            "codec_conditions": {"type": "array", "maxItems": 16, "items": {"type": "object", "additionalProperties": false, "required": ["Condition", "Property", "Value"],
              "properties": {"Condition": {"type": "string", "enum": ["Equals", "NotEquals", "LessThanEqual", "GreaterThanEqual", "EqualsAny"]}, "Property": {"type": "string"}, "Value": {"type": "string"}}}}}},
          "state": {"type": "string", "enum": ["waargenomen", "voorgesteld", "bevestigd", "actief", "ingetrokken", "te_herbevestigen"]},
          "source": {"type": "string", "enum": ["probe", "outcome", "android_tv_report", "user", "admin", "import"]},
          "evidence_count": {"type": "integer", "minimum": 0}, "decided_role": {"type": "string", "nullable": true, "enum": ["user", "admin", null]},
          "decided_at": {"type": "string", "format": "date-time", "nullable": true}, "etag": {"type": "string"}
        }
      },
      "RegelBesluitZelfVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["decision"],
        "properties": {"decision": {"type": "string", "enum": ["confirm", "reject"]}, "test_play_session_id": {"type": "string", "maxLength": 128, "description": "Gelukte Direct Play-sessie van dit apparaat in de scope, na het voorstel; verplicht om een verruimende regel te bevestigen"}}
      },
      "RegelBesluitVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["decision"],
        "properties": {"decision": {"type": "string", "enum": ["confirm", "reject", "revoke"]}, "reason": {"type": "string", "maxLength": 200},
          "test_play_session_id": {"type": "string", "maxLength": 128, "description": "Verplicht om een verruimende regel te bevestigen"}}
      },
      "ApparaatVergetenVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["confirm"], "properties": {"confirm": {"type": "boolean", "enum": [true]}}
      },
      "ApparaatVergeten": {
        "type": "object", "additionalProperties": false, "required": ["deleted_rows"], "properties": {"deleted_rows": {"type": "integer", "minimum": 0}}
      },
      "ProbeRapport": {
        "type": "object", "additionalProperties": false, "required": ["suite_version", "results", "measured_at"],
        "description": "Proberapport (E2, F5.5.2 ProbeReport), hooguit 64 KiB; ook geneste objecten weigeren onbekende velden (geen fingerprinting)",
        "properties": {
          "suite_version": {"type": "string", "maxLength": 32},
          "client": {"type": "object", "additionalProperties": false, "properties": {"name": {"type": "string", "maxLength": 64}, "version": {"type": "string", "maxLength": 64},
            "role": {"$ref": "#/components/schemas/ClientRol"}, "layout": {"type": "string", "enum": ["modern", "legacy", "tv", "desktop", "mobile"]}}},
          "results": {"type": "array", "maxItems": 200, "items": {"type": "object", "additionalProperties": false, "required": ["config", "supported", "method"],
            "properties": {
              "config": {"type": "object", "additionalProperties": false, "properties": {
                "type": {"type": "string", "enum": ["media-source", "file"]}, "content_type": {"type": "string", "maxLength": 256},
                "width": {"type": "integer", "minimum": 0}, "height": {"type": "integer", "minimum": 0}, "framerate": {"type": "number", "minimum": 0},
                "bitrate": {"type": "integer", "minimum": 0},
                "hdr_metadata_type": {"type": "string", "nullable": true, "enum": ["smpteSt2086", "smpteSt2094-10", "smpteSt2094-40", null]},
                "color_gamut": {"type": "string", "nullable": true, "enum": ["srgb", "p3", "rec2020", null]},
                "transfer_function": {"type": "string", "nullable": true, "enum": ["srgb", "pq", "hlg", null]},
                "channels": {"type": "string", "nullable": true}, "spatial_rendering": {"type": "boolean", "nullable": true}}},
              "supported": {"type": "boolean"}, "smooth": {"type": "boolean", "nullable": true}, "power_efficient": {"type": "boolean", "nullable": true},
              "method": {"type": "string", "enum": ["mediaCapabilities", "canPlayType", "isTypeSupported", "MediaCodecList", "AudioCapabilities"]}}}},
          "display": {"type": "object", "additionalProperties": false, "properties": {"dynamic_range_high": {"type": "boolean", "nullable": true},
            "video_dynamic_range_high": {"type": "boolean", "nullable": true}, "color_gamut": {"type": "string", "nullable": true, "enum": ["srgb", "p3", "rec2020", null]},
            "width_px": {"type": "integer", "minimum": 0}, "height_px": {"type": "integer", "minimum": 0}}},
          "audio": {"type": "object", "additionalProperties": false, "properties": {"max_channel_count": {"type": "integer", "minimum": 0, "nullable": true},
            "passthrough": {"type": "array", "nullable": true, "maxItems": 32, "items": {"type": "string"}}}},
          "subtitles": {"type": "object", "additionalProperties": false, "properties": {"canvas2d": {"type": "boolean"}, "libass": {"type": "boolean"}}},
          "measured_at": {"type": "string", "format": "date-time"}
        }
      },
      "ProbeOntvangen": {
        "type": "object", "additionalProperties": false, "required": ["probe_id", "derived_rules"],
        "properties": {"probe_id": {"type": "string", "format": "uuid"}, "derived_rules": {"type": "array", "items": {"$ref": "#/components/schemas/Regel"}, "description": "Nieuwe verruimende voorstellen (staat voorgesteld)"}}
      },
      "CorrectieZelfVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["client_advice"],
        "properties": {"client_advice": {"type": "boolean", "description": "Opt-in voor profieladvies op een officiële app met serverweb"}}
      },
      "CorrectieZelf": {
        "type": "object", "additionalProperties": false, "required": ["client_advice", "role"],
        "properties": {"client_advice": {"type": "boolean"}, "role": {"$ref": "#/components/schemas/ClientRol"}}
      },
      "CorrectieBeheerVerzoek": {
        "type": "object", "additionalProperties": false, "minProperties": 1,
        "properties": {
          "client_advice": {"type": "boolean", "description": "Opt-in voor profieladvies (officiële app met serverweb)"},
          "server_correction": {"type": "boolean", "description": "Serverzijdige correctie: alleen een stock-client, alleen beperkend (Direct Play uit voor een combinatie met een actieve weigerregel); nooit de MediaGuard-afspeeltest"}
        }
      },
      "CorrectieBeheer": {
        "type": "object", "additionalProperties": false, "required": ["client_advice", "server_correction", "effective_rules"],
        "properties": {
          "client_advice": {"type": "boolean"}, "server_correction": {"type": "boolean"},
          "effective_rules": {"type": "array", "items": {"type": "string", "pattern": "^r_[0-9a-f]{32}$"}, "description": "Weigerregels die de server voor dit apparaat toepast"}
        }
      },
      "ApparaatZelf": {
        "type": "object", "additionalProperties": false, "required": ["device_id", "role", "client", "client_version", "state", "first_seen", "last_seen", "rules", "client_advice", "server_correction", "observed_at"],
        "description": "Het eigen apparaat; stats ontbreekt voor een kinderprofiel. Rol en opt-in uit de laatste probe, E8b en E12; alle geleerde regels (B03-066), ook ingetrokken.",
        "properties": {
          "device_id": {"type": "string", "pattern": "^o_[0-9a-f]{32}$"}, "role": {"$ref": "#/components/schemas/ClientRol"},
          "client": {"type": "string", "nullable": true}, "client_version": {"type": "string", "nullable": true},
          "state": {"type": "string", "enum": ["actief", "inactief", "onbekend"]},
          "first_seen": {"type": "string", "format": "date-time", "nullable": true}, "last_seen": {"type": "string", "format": "date-time", "nullable": true},
          "rules": {"type": "array", "items": {"$ref": "#/components/schemas/Regel"}}, "client_advice": {"type": "boolean"},
          "server_correction": {"type": "boolean", "description": "Opt-in van een beheerder voor de serverzijdige correctie (B03-068); alleen beperkend"},
          "stats": {"$ref": "#/components/schemas/AfspeelGroep"}, "observed_at": {"type": "string", "format": "date-time"}
        }
      },
      "ApparatenPagina": {
        "type": "object", "additionalProperties": false, "required": ["items", "next_cursor"],
        "properties": {
          "items": {"type": "array", "items": {"type": "object", "additionalProperties": false,
            "required": ["device_id", "client", "client_version", "state", "first_seen", "last_seen", "starts", "direct_play_ratio"],
            "properties": {
              "device_id": {"type": "string", "pattern": "^o_[0-9a-f]{32}$"}, "client": {"type": "string"}, "client_version": {"type": "string"},
              "state": {"type": "string", "enum": ["actief", "inactief"]}, "first_seen": {"type": "string", "format": "date-time"},
              "last_seen": {"type": "string", "format": "date-time"}, "starts": {"type": "integer", "minimum": 0},
              "direct_play_ratio": {"type": "number", "nullable": true}
            }}},
          "next_cursor": {"type": "string", "nullable": true}
        }
      },
      "ApparatenMediaGuardDv": {
        "type": "object", "additionalProperties": false, "required": ["status", "items", "deeplink"],
        "properties": {
          "status": {"type": "string", "enum": ["ok", "onbekend"]}, "deeplink": {"type": "string", "nullable": true, "description": "Alleen een http(s)-adres op een toegestane host"},
          "items": {"type": "array", "items": {"type": "object", "additionalProperties": false, "required": ["client", "server", "container", "codec", "dv_profile"],
            "properties": {"client": {"type": "string", "nullable": true}, "server": {"type": "string", "nullable": true}, "container": {"type": "string", "nullable": true},
              "codec": {"type": "string", "nullable": true}, "dv_profile": {"type": "integer", "nullable": true}}}}
        }
      },
      "UitkomstVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["play_session_id", "item_id", "method", "outcome"],
        "properties": {
          "play_session_id": {"type": "string", "maxLength": 128}, "item_id": {"type": "string", "maxLength": 64, "description": "Alleen als pseudoniem bewaard en na 24 uur gewist"},
          "media_source_id": {"type": "string", "maxLength": 64}, "method": {"type": "string", "enum": ["DirectPlay", "DirectStream", "Transcode"]},
          "outcome": {"type": "string", "enum": ["ok", "stall", "decode_error", "network_error", "unsupported", "user_abort"]},
          "first_frame_ms": {"type": "integer", "minimum": 0, "nullable": true}, "stall_ms": {"type": "integer", "minimum": 0, "nullable": true},
          "fallback_from": {"type": "string", "enum": ["DirectPlay", "DirectStream", null], "nullable": true},
          "combination": {"$ref": "#/components/schemas/Combinatie"}, "bitrate_test_kbps": {"type": "integer", "minimum": 0, "nullable": true}
        }
      },
      "UitkomstOntvangen": {
        "type": "object", "additionalProperties": false, "required": ["accepted", "rule_changes"],
        "properties": {"accepted": {"type": "boolean", "enum": [true]}, "rule_changes": {"type": "array", "items": {"type": "string"}}}
      },
      "AfspeelUitleg": {
        "type": "object", "additionalProperties": false, "required": ["play_session_id", "method", "role", "reasons", "reasons_nl", "applied_rules", "rules_nl", "outcome", "fallback_from", "combination", "hardware", "audio", "subtitle", "bandwidth", "quality_label", "feedback_requested"],
        "properties": {
          "play_session_id": {"type": "string"}, "method": {"type": "string", "enum": ["DirectPlay", "DirectStream", "Transcode"]},
          "role": {"type": "string", "enum": ["jelly_leon_web", "jelly_leon_app", "official_app_serverweb", "stock_native", "unknown"]},
          "reasons": {"type": "array", "items": {"type": "string", "description": "upstream TranscodeReason-namen"}}, "reasons_nl": {"type": "array", "items": {"type": "string"}},
          "applied_rules": {"type": "array", "items": {"type": "string"}}, "rules_nl": {"type": "array", "items": {"type": "string"}},
          "outcome": {"type": "string", "enum": ["onbekend", "ok", "stall", "decode_error", "network_error", "unsupported", "user_abort"]},
          "fallback_from": {"type": "string", "enum": ["DirectPlay", "DirectStream", null], "nullable": true},
          "combination": {"$ref": "#/components/schemas/Combinatie"},
          "hardware": {"type": "object", "additionalProperties": false, "required": ["acceleration", "lane_role", "node_id", "work_class", "routing"],
            "properties": {"acceleration": {"type": "string"}, "lane_role": {"type": "string", "enum": ["uhd770_class", "a310_class", "single_node", "software", "unknown"]},
              "node_id": {"type": "string", "nullable": true}, "work_class": {"type": "string", "nullable": true}, "routing": {"type": "string", "enum": ["planned", "passthrough"]}}},
          "audio": {"type": "object", "additionalProperties": false, "required": ["action", "channels_from", "channels_to"],
            "properties": {"action": {"type": "string", "enum": ["direct", "transcode", "downmix"]}, "channels_from": {"type": "integer", "nullable": true}, "channels_to": {"type": "integer", "nullable": true}}},
          "subtitle": {"type": "object", "additionalProperties": false, "required": ["delivery", "burn_in_reason"],
            "properties": {"delivery": {"type": "string", "enum": ["External", "Encode", null], "nullable": true}, "burn_in_reason": {"type": "string", "nullable": true}}},
          "bandwidth": {"type": "object", "additionalProperties": false, "required": ["max_streaming_bitrate", "bitrate_test_kbps"],
            "properties": {"max_streaming_bitrate": {"type": "integer", "nullable": true}, "bitrate_test_kbps": {"type": "integer", "nullable": true}}},
          "quality_label": {"type": "object", "nullable": true, "additionalProperties": false, "required": ["code", "text_nl", "reasons"],
            "properties": {"code": {"type": "string", "enum": ["audio_transcoded", "audio_downmix", "video_transcoded", "software_transcode", "hdr_to_sdr", "dolby_vision_converted", "subtitle_burned_in"]}, "text_nl": {"type": "string"},
              "reasons": {"type": "array", "items": {"type": "string"}}}},
          "feedback_requested": {"type": "boolean"}
        }
      },
      "AfspeelStatistiek": {
        "type": "object", "additionalProperties": false, "required": ["window", "group_by", "groups"],
        "properties": {
          "window": {"type": "object", "additionalProperties": false, "required": ["from", "to"], "properties": {"from": {"type": "string", "format": "date-time"}, "to": {"type": "string", "format": "date-time"}}},
          "group_by": {"type": "string", "enum": ["client", "device", "combination"]},
          "groups": {"type": "array", "items": {"$ref": "#/components/schemas/AfspeelGroep"}}
        }
      },
      "ModuleBundel": {
        "type": "object", "additionalProperties": false, "required": ["module"],
        "properties": {
          "module": {"type": "string"},
          "schema_version": {"type": "string", "enum": ["1.0"]},
          "instellingen": {"$ref": "#/components/schemas/ModuleInstellingen"},
          "sessies": {"type": "integer", "minimum": 0},
          "regels": {"type": "array", "maxItems": 10000, "description": "Devices: geleerde regels; verruimende gaan bij import terug naar voorgesteld", "items": {"type": "object"}},
          "bevindingen": {"type": "integer", "minimum": 0},
          "onderdrukt": {"type": "integer", "minimum": 0},
          "preview_hash": {"type": "string", "pattern": "^[0-9a-f]{64}$", "description": "SHA-256 van de JSON-inhoud met gesorteerde objectvelden, zonder dit veld. Optioneel voor oudere exports."}
        }
      },
      "ModuleImportVoorbeeld": {
        "type": "object", "additionalProperties": false, "required": ["preview_hash", "counts"],
        "properties": {
          "preview_hash": {"type": "string", "pattern": "^[0-9a-f]{64}$"},
          "counts": {"$ref": "#/components/schemas/ModuleAantallen"}
        }
      },
      "ModuleExport": {
        "type": "object", "additionalProperties": false, "required": ["created_at", "module", "schema_version", "tables", "counts"],
        "properties": {
          "created_at": { "type": "string", "format": "date-time" },
          "module": { "type": "string", "enum": ["devices", "quality", "recommendations"] },
          "schema_version": { "type": "integer", "enum": [1] },
          "tables": {
            "type": "object", "additionalProperties": { "type": "array", "items": { "type": "object" } },
            "description": "Instellingen en rijen uit playback_sessions (Devices) of findings, suppressions en scans (Quality). Accountverwijzingen zijn per module gepseudonimiseerd."
          },
          "counts": { "$ref": "#/components/schemas/ModuleAantallen" }
        }
      },
      "ModuleWisVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["export_sha256"],
        "properties": { "export_sha256": { "type": "string", "pattern": "^[0-9a-f]{64}$", "description": "SHA-256 van de ongewijzigde bytes van de gedownloade beheerexport." } }
      },
      "ModuleWisResultaat": {
        "type": "object", "additionalProperties": false, "required": ["counts", "applied"],
        "properties": { "counts": { "$ref": "#/components/schemas/ModuleAantallen" }, "applied": { "type": "boolean" } }
      },
      "ModuleWisAllesResultaat": {
        "type": "object", "additionalProperties": false, "required": ["counts", "applied", "also_removed", "remaining"],
        "properties": {
          "counts": { "$ref": "#/components/schemas/ModuleAantallen" }, "applied": { "type": "boolean" },
          "also_removed": { "type": "object", "additionalProperties": { "type": "integer", "minimum": 0 }, "description": "Rijen buiten de export: GPU-toewijzing, capaciteit en de back-up van encoding.xml" },
          "remaining": { "type": "array", "items": { "type": "string" }, "description": "Wat bewust blijft (F5.4.3)" }
        }
      },
      "ModuleInstellingen": {
        "type": "object", "additionalProperties": false, "required": ["bewaar_dagen"],
        "properties": { "bewaar_dagen": { "type": "integer", "minimum": 1, "maximum": 365 } }
      },
      "ModuleInstellingenVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["bewaar_dagen"],
        "properties": { "bewaar_dagen": { "type": "integer", "minimum": 1, "maximum": 365 } }
      },
      "OvernameStand": {
        "type": "object", "additionalProperties": false,
        "required": ["instellingen", "sleutels", "bezig", "laatste", "doel_gestopt", "runs", "mag", "overstap_toegestaan"],
        "description": "Stand van de overname-assistent (ADR-0036). Het doel is altijd deze installatie zelf.",
        "properties": {
          "instellingen": {"type": "object", "additionalProperties": false, "required": ["emby_url", "paden", "gebruikers"], "properties": {"emby_url": {"type": "string", "nullable": true}, "paden": {"type": "array", "items": {"type": "string"}}, "gebruikers": {"type": "array", "items": {"type": "string"}}}},
          "sleutels": {"type": "object", "additionalProperties": false, "required": ["emby", "jelly_leon"], "description": "Alleen of elke sleutel is ingesteld, nooit de waarde.", "properties": {"emby": {"type": "boolean"}, "jelly_leon": {"type": "boolean"}}},
          "bezig": {"type": "object", "nullable": true, "additionalProperties": false, "required": ["stap", "gestart"], "properties": {"stap": {"type": "string", "enum": ["inventaris", "proefrun", "delta", "overzetten"]}, "gestart": {"type": "string", "format": "date-time"}}},
          "laatste": {"type": "object", "nullable": true, "additionalProperties": false, "required": ["stap", "exitcode", "melding", "run", "tijd"], "properties": {"stap": {"type": "string", "enum": ["inventaris", "proefrun", "delta", "overzetten"]}, "exitcode": {"type": "integer", "nullable": true, "description": "null bij een tijdslimiet"}, "melding": {"type": "string", "description": "Vaste Nederlandse melding per exitcode"}, "run": {"type": "string", "nullable": true}, "tijd": {"type": "string", "format": "date-time"}}},
          "doel_gestopt": {"type": "boolean", "description": "Een stap eindigde met exitcode 9. Overzetten en delta blijven dicht tot een nieuwe proefrun slaagt."},
          "runs": {"type": "array", "items": {"type": "object", "additionalProperties": false, "required": ["id", "soort", "rapport", "akkoord", "overstap_toegestaan"], "properties": {"id": {"type": "string", "pattern": "^[0-9]{8}T[0-9]{12}Z-(inventaris|proefrun|overzetting)$"}, "soort": {"type": "string", "enum": ["inventaris", "proefrun", "overzetting"]}, "rapport": {"type": "boolean"}, "akkoord": {"type": "boolean"}, "overstap_toegestaan": {"type": "boolean"}}}},
          "mag": {"type": "object", "additionalProperties": false, "required": ["overzetten", "delta"], "properties": {"overzetten": {"type": "string", "nullable": true, "description": "De proefrun met volledig akkoord die nu overgezet mag worden"}, "delta": {"type": "boolean"}}},
          "overstap_toegestaan": {"type": "boolean"}
        }
      },
      "OvernameRun": {
        "type": "object", "additionalProperties": false, "required": ["id", "soort", "rapport", "akkoord", "akkoord_volledig", "controle"],
        "properties": {
          "id": {"type": "string"},
          "soort": {"type": "string", "enum": ["inventaris", "proefrun", "overzetting"]},
          "rapport": {"type": "object", "description": "rapport.json van de tool (jelly-leon/emby-overname-rapport/1) met toestand.gebruikers[].afhandellijst, of inventaris.json"},
          "akkoord": {"type": "object", "nullable": true, "description": "Opgeslagen akkoord (jelly-leon/emby-overname-akkoord/1)"},
          "akkoord_volledig": {"type": "boolean"},
          "controle": {"type": "object", "nullable": true, "additionalProperties": false, "required": ["overstap_toegestaan", "exitcode", "melding", "tijd"], "properties": {"overstap_toegestaan": {"type": "boolean"}, "exitcode": {"type": "integer", "nullable": true}, "melding": {"type": "string"}, "tijd": {"type": "string", "format": "date-time"}}}
        }
      },
      "OvernameInstellingen": {
        "type": "object", "additionalProperties": false, "required": ["emby_url"],
        "properties": {
          "emby_url": {"type": "string", "maxLength": 2048, "description": "http(s)-adres van Emby; alleen GET"},
          "paden": {"type": "array", "maxItems": 50, "items": {"type": "string", "maxLength": 1024}, "description": "<emby-pad>=<jelly-leon-pad>"},
          "gebruikers": {"type": "array", "maxItems": 500, "items": {"type": "string", "maxLength": 512}, "description": "<emby-naam>=<jelly-leon-naam>"}
        }
      },
      "OvernameSleutels": {
        "type": "object", "additionalProperties": false,
        "properties": {
          "emby_api_key": {"type": "string", "pattern": "^[A-Za-z0-9._~-]{16,256}$", "writeOnly": true},
          "jelly_leon_api_key": {"type": "string", "pattern": "^[A-Za-z0-9._~-]{16,256}$", "writeOnly": true}
        }
      },
      "OvernameAkkoord": {
        "type": "object", "additionalProperties": false, "required": ["verschillen"],
        "properties": {"verschillen": {"type": "array", "items": {"type": "string", "pattern": "^V-[0-9a-f]{12}$"}, "description": "Elk verschil uit het rapport, afzonderlijk bevestigd"}}
      },
      "OvernameOverzetten": {
        "type": "object", "additionalProperties": false, "required": ["run"],
        "properties": {"run": {"type": "string", "description": "De proefrun met volledig akkoord"}}
      }
    }
    """;

    private static readonly JsonSerializerOptions _opmaak = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly Dictionary<int, string> _uitleg = new()
    {
        [400] = "Idempotency-Key ontbreekt of is geen UUID.",
        [401] = "Niet aangemeld, niet gekoppeld (not_linked) of een ongeldig token; zie details.reason.",
        [403] = "Niet toegestaan voor dit account (kinderprofiel, rol kind of geen beheerder).",
        [404] = "Niet gevonden, of de module staat uit.",
        [409] = "Een verzoek met dezelfde Idempotency-Key wordt nog verwerkt.",
        [412] = "If-Match klopt niet meer; details.huidige_etag geeft de huidige ETag.",
        [413] = "Het verzoek is groter dan 1 MiB.",
        [422] = "Ongeldige invoer (details.fouten) of een hergebruikte Idempotency-Key.",
        [428] = "If-Match ontbreekt.",
        [429] = "Er zijn te veel openstaande importvoorbeelden.",
        [501] = "Niet beschikbaar in deze versie (capability_unavailable).",
        [503] = "Eigen opslag of herhaalcontrole tijdelijk niet beschikbaar; zie Retry-After.",
    };

    /// <summary>Het volledige OpenAPI-document, deterministisch opgebouwd.</summary>
    public static JsonObject Bouw()
    {
        var document = JsonNode.Parse(Vast)!.AsObject();
        var schemas = document["components"]!["schemas"]!.AsObject();
        foreach (var (naam, schema) in JsonNode.Parse(Schemas)!.AsObject())
        {
            schemas[naam] = schema!.DeepClone();
        }

        foreach (var (naam, schema) in JsonNode.Parse(TranscodeSchemas)!.AsObject())
        {
            schemas[naam] = schema!.DeepClone();
        }

        schemas["Fout"]!["properties"]!["code"]!["enum"] = new JsonArray(
            Fouten.Catalogus.Keys.OrderBy(k => k, StringComparer.Ordinal).Select(k => (JsonNode)k).ToArray());

        var paden = document["paths"]!.AsObject();
        foreach (var route in RouteTable.Alle)
        {
            if (paden[route.Pad] is not JsonObject pad)
            {
                pad = new JsonObject();
                paden[route.Pad] = pad;
            }

            pad[route.Methode.ToLowerInvariant()] = Operatie(route);
        }

        return document;
    }

    public static string Tekst() => Bouw().ToJsonString(_opmaak) + "\n";

    /// <summary>De statuscodes die een route volgens de pipeline kan geven.</summary>
    public static IReadOnlyList<int> Statussen(RouteSpec route)
    {
        var codes = new SortedSet<int> { 401, 403, 413, 503 };
        var heeftPadParameter = route.Pad.Contains('{', StringComparison.Ordinal);
        if (route.AntwoordSchema == "Fout")
        {
            codes.Add(501);
        }
        else
        {
            codes.Add(route.Id switch { "watch.purge" or "watch.participants.remove" => 202, "recommendations.feedback.post" or "watch.invites.create" or "watch.followers.add" or "quality.suppression.create" => 201, "recommendations.feedback.delete" or "watch.telemetry" or "quality.suppression.delete" => 204, "recommendations.rebuild" or "recommendations.evaluate" or "recommendations.export.create" or "playback.outcomes" or "devices.self.probe" or "segments.report" or "segments.analyze" or "subtitles.jobs" => 202, _ => 200 });
        }

        if (route.Id == "transcode.plan")
        {
            codes.Remove(200);
            codes.Add(202);
        }

        if (route.Module is not null || heeftPadParameter || route.Id == "privacy.kid.confirm")
        {
            codes.Add(404);
        }

        if (route.AntwoordSchema == "ModuleExport" || route.Id == "recommendations.rebuild")
        {
            codes.Add(409);
        }

        // B03-075: analysis_pending, later_correction_exists en already_queued.
        if (route.Id is "livetv.recordings.create" or "livetv.recordings.cancel")
        {
            codes.Add(409);
        }

        if (route.Id is "segments.correct" or "segments.undo" or "segments.analyze")
        {
            codes.Add(409);
        }

        // B1 (audit N5): vertalen staat standaard uit of de motor is geweigerd (501 capability_unavailable).
        if (route.Id is "subtitles.jobs")
        {
            codes.Add(501);
        }

        // B03-022: privacyroutes vragen een actieve decorator (501 capability_unavailable).
        if (route.Id is "watch.meta.put" or "watch.invites.create" or "watch.participants.remove" or "watch.followers.add" or "watch.followers.remove")
        {
            codes.Add(501);
        }

        if (route.Idempotentie == JlIdem.Verplicht)
        {
            codes.UnionWith([400, 409, 422]);
        }

        if (route.HeeftBody || route.Id is "connector.items" or "connector.events" or "watch.groups" or "segments.item" or "segments.families" or "segments.orphans" or "segments.export" or "segments.history" or "segments.review" or "segments.quality"
            or "recommendations.home" or "recommendations.similar" or "recommendations.onboarding.candidates" or "recommendations.feedback.list"
            or "devices.list" or "playback.stats" or "devices.self.advice" or "subtitles.coverage" or "subtitles.translations" or "subtitles.translation.cues" or "subtitles.translation.srt" or "subtitles.glossary" or "metadata.conflicts" or "metadata.sections" or "livetv.recordings.list" or "scenes.search" or "scenes.item")
        {
            codes.Add(422);
        }

        if (route.IfMatch)
        {
            codes.UnionWith([412, 428]);
        }

        if (route.Id == "modules.import.apply")
        {
            codes.Add(412);
        }

        if (route.Id is "recommendations.feedback.post" or "recommendations.evaluate" or "playback.outcomes" or "devices.self.probe" or "watch.telemetry" or "watch.invites.create" or "segments.report")
        {
            codes.Add(429);
        }

        if (route.Id is "segments.import.preview" or "modules.import.preview")
        {
            codes.UnionWith([409, 429]);
        }

        return [.. codes];
    }

    private static JsonObject Operatie(RouteSpec route)
    {
        var parameters = new JsonArray();
        foreach (Match m in PadParameter().Matches(route.Pad))
        {
            parameters.Add(Parameter(m.Groups[1].Value, "path", true, "string", null));
        }

        if (route.Id == "segments.item")
        {
            var view = Parameter("view", "query", false, "string", "Kandidaatset voor beheerders en aangewezen volwassen editors.");
            view["schema"]!["enum"] = new JsonArray("published", "candidate");
            parameters.Add(view);
        }

        if (route.Id == "scenes.search")
        {
            parameters.Add(Parameter("q", "query", true, "string", "Zoektekst (2 tot 200 tekens); hoofdletters en accenten tellen niet."));
            parameters.Add(Parameter("cursor", "query", false, "string", "De next_cursor van de vorige pagina"));
            parameters.Add(Parameter("limit", "query", false, "integer", "1 tot 50"));
        }

        if (route.Id == "scenes.item")
        {
            parameters.Add(Parameter("item_id", "query", true, "string", "Het item; onzichtbaar of onbekend geeft 404."));
            parameters.Add(Parameter("cursor", "query", false, "string", "De next_cursor van de vorige pagina"));
            parameters.Add(Parameter("limit", "query", false, "integer", "1 tot 200"));
        }

        if (route.Id == "subtitles.coverage")
        {
            parameters.Add(Parameter("library_id", "query", false, "string", "Beperk tot één bibliotheek-ID."));
            parameters.Add(Parameter("cursor", "query", false, "string", "De next_cursor van de vorige pagina"));
            parameters.Add(Parameter("limit", "query", false, "integer", "1 tot 200"));
        }

        if (route.Id == "livetv.recordings.list")
        {
            var st = Parameter("status", "query", false, "string", "Alleen opnames met deze status.");
            st["schema"]!["enum"] = new JsonArray("gepland", "bezig", "voltooid", "mislukt", "gestopt", "vervallen");
            parameters.Add(st);
            parameters.Add(Parameter("limit", "query", false, "integer", "1 tot 500"));
        }

        if (route.Id == "metadata.sections")
        {
            parameters.Add(Parameter("cursor", "query", false, "string", "De next_cursor van de vorige pagina"));
            parameters.Add(Parameter("limit", "query", false, "integer", "1 tot 200"));
        }

        if (route.Id == "metadata.conflicts")
        {
            var status = Parameter("status", "query", false, "string", "open (standaard) of resolved");
            status["schema"]!["enum"] = new JsonArray("open", "resolved");
            parameters.Add(status);
            parameters.Add(Parameter("cursor", "query", false, "string", "De next_cursor van de vorige pagina"));
            parameters.Add(Parameter("limit", "query", false, "integer", "1 tot 200"));
        }

        if (route.Id == "watch.admission")
        {
            parameters.Add(Parameter("item_id", "query", false, "string", "Item dat de groep gaat starten (uuid); zonder deze parameter geldt het huidige item van de groep. Ongeldig geeft 422; onbekend geeft status onbekend."));
        }

        if (route.Id == "segments.families")
        {
            parameters.Add(Parameter("series_id", "query", true, "string", "De serie waarvan de families worden getoond."));
        }

        if (route.Id is "segments.export" or "segments.orphans")
        {
            parameters.Add(Parameter("library_id", "query", false, "string", "Beperk tot één bibliotheek-ID."));
        }

        if (route.Id == "segments.quality")
        {
            parameters.Add(Parameter("library_id", "query", false, "string", "Beperk tot één bibliotheek-ID."));
            parameters.Add(Parameter("since", "query", false, "string", "ISO-8601-tijd; meldingen en correcties vanaf dit moment."));
        }

        if (route.Id == "segments.history")
        {
            parameters.Add(Parameter("cursor", "query", false, "string", "De next_cursor van de vorige pagina"));
            parameters.Add(Parameter("limit", "query", false, "integer", "1 tot 200"));
        }

        if (route.Id == "segments.review")
        {
            parameters.Add(Parameter("library_id", "query", false, "string", "Beperk tot één bibliotheek-ID."));
            parameters.Add(Parameter("series_id", "query", false, "string", "Beperk tot één serie-ID."));
            var reden = Parameter("reason", "query", false, "string", "Alleen punten met deze reden.");
            reden["schema"]!["enum"] = new JsonArray("low_confidence", "conflict", "report", "realign_failed", "qc_sample", "propagation");
            parameters.Add(reden);
            parameters.Add(Parameter("cursor", "query", false, "string", "De next_cursor van de vorige pagina"));
            parameters.Add(Parameter("limit", "query", false, "integer", "1 tot 200"));
        }

        if (route.Id == "connector.items")
        {
            parameters.Add(Parameter("type", "query", true, "string", "Een itemtype uit discover (permissions items:<type>:read)"));
            parameters.Add(Parameter("group_by", "query", false, "string", "Niet ondersteund: items zijn al per apparaatklasse en rol gegroepeerd; device geeft 403 (forbidden, reason group_by_device), elke andere waarde 422"));
        }

        if (route.Id is "connector.items" or "connector.events" or "watch.groups")
        {
            parameters.Add(Parameter("cursor", "query", false, "string", "De next_cursor van de vorige pagina"));
            parameters.Add(Parameter("limit", "query", false, "integer", "1 tot 200"));
        }

        if (route.Id is "recommendations.home" or "recommendations.similar" or "recommendations.onboarding.candidates")
        {
            parameters.Add(Parameter("limit", "query", false, "integer", "1 tot 50"));
        }

        if (route.Id == "devices.list")
        {
            parameters.Add(Parameter("cursor", "query", false, "string", "De next_cursor van de vorige pagina"));
            parameters.Add(Parameter("limit", "query", false, "integer", "1 tot 200"));
            var staat = Parameter("state", "query", false, "string", "Alleen actieve of inactieve apparaten.");
            staat["schema"]!["enum"] = new JsonArray("actief", "inactief");
            parameters.Add(staat);
        }

        if (route.Id == "devices.self.advice")
        {
            var rol = Parameter("role", "query", false, "string", "De rol die de client voor zichzelf bepaalde; ontbreekt hij, dan de rol van de laatste probe. Onbekend telt als stock.");
            rol["schema"]!["enum"] = new JsonArray("jelly_leon_web", "jelly_leon_app", "official_app_serverweb", "stock_native", "unknown");
            parameters.Add(rol);
            parameters.Add(Parameter("client_version", "query", false, "string", "Hooguit 64 tekens; probe_requested is waar zolang er voor deze versie geen probe is."));
        }

        if (route.Id == "playback.stats")
        {
            parameters.Add(Parameter("from", "query", false, "string", "ISO-8601; standaard 30 dagen voor to"));
            parameters.Add(Parameter("to", "query", false, "string", "ISO-8601; standaard nu"));
            var groep = Parameter("group_by", "query", false, "string", "Standaard client. Apparaatklasse en rol volgen met B03-068.");
            groep["schema"]!["enum"] = new JsonArray("client", "device", "combination");
            parameters.Add(groep);
        }

        if (route.Id == "recommendations.feedback.list")
        {
            parameters.Add(Parameter("cursor", "query", false, "string", "De next_cursor van de vorige pagina"));
            parameters.Add(Parameter("limit", "query", false, "integer", "1 tot 200"));
        }

        if (route.WisModule is not null)
        {
            var dryRun = Parameter("dry_run", "query", false, "boolean", "Standaard een voorbeeld. Alleen false voert de verwijdering uit.");
            dryRun["schema"]!["default"] = true;
            parameters.Add(dryRun);
        }

        if (route.Idempotentie == JlIdem.Verplicht)
        {
            parameters.Add(Parameter("Idempotency-Key", "header", true, "string", "UUID; dezelfde sleutel met hetzelfde verzoek geeft het oorspronkelijke antwoord met Idempotent-Replay: true"));
        }

        if (route.IfMatch)
        {
            parameters.Add(Parameter("If-Match", "header", true, "string", "De ETag van de laatste GET"));
        }

        var antwoorden = new JsonObject();
        foreach (var status in Statussen(route))
        {
            var schema = status < 300 ? route.AntwoordSchema : "Fout";
            if (status == 204)
            {
                antwoorden["204"] = new JsonObject { ["description"] = route.Samenvatting };
                continue;
            }

            antwoorden[status.ToString(System.Globalization.CultureInfo.InvariantCulture)] = new JsonObject
            {
                ["description"] = status < 300 ? route.Samenvatting : status == 429 && route.Id == "recommendations.feedback.post" ? "Te veel feedback: hooguit 60 per minuut per gebruiker (Retry-After)." : _uitleg[status],
                ["content"] = new JsonObject
                {
                    ["application/json"] = new JsonObject { ["schema"] = new JsonObject { ["$ref"] = "#/components/schemas/" + schema } },
                },
            };
        }

        if (route.AntwoordSchema == "ModuleExport")
        {
            antwoorden["200"]!["headers"] = new JsonObject
            {
                ["ETag"] = new JsonObject
                {
                    ["description"] = "SHA-256 van de exacte JSON-bytes tussen dubbele aanhalingstekens.",
                    ["schema"] = new JsonObject { ["type"] = "string" },
                },
            };
            antwoorden["409"]!["description"] = "Het opslagschema past niet bij deze moduleversie (export_schema_changed).";
        }

        if (route.Id is "segments.correct" or "segments.undo")
        {
            antwoorden["409"]!["description"] = "Nog geen analyse van het item (analysis_pending), een latere correctie bouwt erop voort of is al ongedaan (later_correction_exists), of de idempotentiesleutel is in gebruik.";
        }

        if (route.Id == "segments.analyze")
        {
            antwoorden["409"]!["description"] = "Er staat al een open taak voor dit bereik (already_queued, met job_id), of de idempotentiesleutel is in gebruik.";
            antwoorden["503"]!["description"] = "De analysewerker of de planner is niet beschikbaar (worker_unavailable).";
        }

        if (route.Id == "segments.report")
        {
            antwoorden["403"]!["description"] = "Een kinderprofiel kan geen melding doen (kid_profile).";
            antwoorden["429"]!["description"] = "Te veel meldingen: hooguit ReportRateLimitPerUserPerDay (standaard 20) per gebruiker per 24 uur (Retry-After).";
        }

        if (route.Id is "devices.self.advice" or "devices.self" or "devices.self.correction")
        {
            antwoorden["200"]!["headers"] = new JsonObject
            {
                ["ETag"] = new JsonObject
                {
                    ["description"] = route.Id == "devices.self.advice"
                        ? "Hash van het advies; de client vergelijkt hem zelf (geen 304: de plugin geeft nooit een 3xx, R-HARDE-EIS-20)."
                        : "Stand van het apparaat; If-Match van PUT /media/v1/devices/self/correction.",
                    ["schema"] = new JsonObject { ["type"] = "string" },
                },
            };
        }

        if (route.MaxBytes != Fouten.MaxBodyBytes)
        {
            antwoorden["413"]!["description"] = $"Het verzoek is groter dan {route.MaxBytes / 1024} KiB (details.max_bytes).";
        }

        if (route.WisModule is not null)
        {
            antwoorden["409"]!["description"] = "Export ontbreekt, is beschadigd of verlopen (export_required), gegevens of schema zijn gewijzigd (export_changed, export_schema_changed), de verwijdering zou andere rijen raken (purge_conflict), of de idempotentiesleutel is in gebruik.";
        }

        var operatie = new JsonObject
        {
            ["operationId"] = "Jl" + string.Concat(route.Id.Split('.').Select(d => char.ToUpperInvariant(d[0]) + d[1..])),
            ["summary"] = route.Samenvatting,
            ["tags"] = new JsonArray(route.Module ?? (route.Auth == JlAuth.Hub ? "connector" : "beheer")),
            ["security"] = new JsonArray(new JsonObject { [route.Auth == JlAuth.Hub ? "HubJwt" : "CustomAuthentication"] = new JsonArray() }),
        };
        if (route.Auth == JlAuth.GebruikersSessie)
        {
            operatie["description"] = "Vereist een persoonlijke Jellyfin-sessie. De groepslijst volgt de SyncPlay-rechten. Diagnose vereist lidmaatschap of beheerrecht.";
        }

        if (route.Auth == JlAuth.PersoonlijkeBeheerder)
        {
            operatie["description"] = "Vereist een persoonlijke Jellyfin-sessie van een volwassen beheerder.";
        }

        if (route.Auth == JlAuth.OndertitelGebruiker)
        {
            operatie["description"] = "Vereist een persoonlijke Jellyfin-sessie; een kind krijgt 404. Alleen items die de gebruiker mag zien.";
        }

        if (route.Auth == JlAuth.OndertitelBeheer)
        {
            operatie["description"] = "Vereist een persoonlijke Jellyfin-sessie van een ondertitelbeheerder (Policies.SubtitleManagement) of beheerder (403 subtitle_management_required); een kind krijgt 404. Zonder beheerrecht alleen items die de gebruiker mag zien.";
        }

        if (route.Vrijstelling is not null)
        {
            var vrijstelling = "Geen Idempotency-Key: " + route.Vrijstelling + ".";
            operatie["description"] = operatie["description"] is { } uitleg ? uitleg.GetValue<string>() + " " + vrijstelling : vrijstelling;
        }

        if (parameters.Count > 0)
        {
            operatie["parameters"] = parameters;
        }

        if (route.VerzoekSchema is not null)
        {
            operatie["requestBody"] = new JsonObject
            {
                ["required"] = true,
                ["content"] = new JsonObject
                {
                    ["application/json"] = new JsonObject { ["schema"] = new JsonObject { ["$ref"] = "#/components/schemas/" + route.VerzoekSchema } },
                },
            };
        }

        operatie["responses"] = antwoorden;
        return operatie;
    }

    private static JsonObject Parameter(string naam, string plek, bool verplicht, string type, string? uitleg)
    {
        var parameter = new JsonObject
        {
            ["name"] = naam,
            ["in"] = plek,
            ["required"] = verplicht,
            ["schema"] = new JsonObject { ["type"] = type },
        };
        if (uitleg is not null)
        {
            parameter["description"] = uitleg;
        }

        return parameter;
    }

    [GeneratedRegex(@"\{([a-z_]+)\}")]
    private static partial Regex PadParameter();
}

/// <summary>Kleine schemacontrole voor de deelverzameling van OpenAPI 3.0 die het document gebruikt.</summary>
internal static class SchemaControle
{
    /// <summary>Geeft de afwijkingen van <paramref name="waarde"/> ten opzichte van het schema; leeg is in orde.</summary>
    public static List<string> Afwijkingen(JsonObject document, string schemaNaam, JsonNode? waarde)
    {
        var fouten = new List<string>();
        Controleer(document, document["components"]!["schemas"]![schemaNaam]!.AsObject(), waarde, schemaNaam, fouten);
        return fouten;
    }

    private static void Controleer(JsonObject document, JsonObject schema, JsonNode? waarde, string pad, List<string> fouten)
    {
        if (schema["$ref"] is JsonNode verwijzing)
        {
            var naam = verwijzing.GetValue<string>().Split('/')[^1];
            schema = document["components"]!["schemas"]![naam]!.AsObject();
        }

        if (waarde is null)
        {
            if (schema["nullable"]?.GetValue<bool>() != true)
            {
                fouten.Add(pad + ": null is niet toegestaan");
            }

            return;
        }

        var type = schema["type"]?.GetValue<string>();
        var soort = waarde.GetValueKind();
        var klopt = type switch
        {
            "object" => soort == JsonValueKind.Object,
            "array" => soort == JsonValueKind.Array,
            "string" => soort == JsonValueKind.String,
            "boolean" => soort is JsonValueKind.True or JsonValueKind.False,
            "integer" => soort == JsonValueKind.Number && waarde.AsValue().TryGetValue<long>(out _),
            _ => true,
        };
        if (!klopt)
        {
            fouten.Add($"{pad}: verwacht {type}, kreeg {soort}");
            return;
        }

        if (schema["enum"] is JsonArray toegestaan && !toegestaan.Any(e => JsonNode.DeepEquals(e, waarde)))
        {
            fouten.Add($"{pad}: waarde staat niet in de enum");
        }

        if (schema["pattern"] is JsonNode patroon && !Regex.IsMatch(waarde.GetValue<string>(), patroon.GetValue<string>()))
        {
            fouten.Add($"{pad}: past niet op het patroon");
        }

        if (schema["format"]?.GetValue<string>() == "date-time" && !DateTimeOffset.TryParse(waarde.GetValue<string>(), out _))
        {
            fouten.Add($"{pad}: geen tijdstip");
        }

        if (schema["format"]?.GetValue<string>() == "uuid" && !Guid.TryParse(waarde.GetValue<string>(), out _))
        {
            fouten.Add($"{pad}: geen UUID");
        }

        if (waarde is JsonArray lijst && schema["items"] is JsonObject itemSchema)
        {
            for (var i = 0; i < lijst.Count; i++)
            {
                Controleer(document, itemSchema, lijst[i], $"{pad}[{i}]", fouten);
            }
        }

        if (waarde is JsonObject o)
        {
            var eigenschappen = schema["properties"] as JsonObject ?? [];
            foreach (var verplicht in schema["required"] as JsonArray ?? [])
            {
                if (!o.ContainsKey(verplicht!.GetValue<string>()))
                {
                    fouten.Add($"{pad}: mist {verplicht}");
                }
            }

            foreach (var (naam, kind) in o)
            {
                if (eigenschappen[naam] is JsonObject kindSchema)
                {
                    Controleer(document, kindSchema, kind, pad + "." + naam, fouten);
                }
                else if (schema["additionalProperties"] is JsonObject vrijSchema)
                {
                    Controleer(document, vrijSchema, kind, pad + "." + naam, fouten);
                }
                else if (schema["additionalProperties"] is JsonValue vrij && !vrij.GetValue<bool>())
                {
                    fouten.Add($"{pad}: onbekend veld {naam}");
                }
            }
        }
    }
}
