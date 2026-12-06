namespace Jellyfin.Plugin.JellyLeon.Tests.Hulp;

/// <summary>De schema's van de GPU-assistent (F5-S3, B03-062, BOUWPLAN F5.5.2 <c>Capabilities</c> en <c>SetupProposal</c>).</summary>
internal static partial class OpenApiBouwer
{
    private const string TranscodeSchemas = """
    {
      "WorkClass": {"type": "string", "enum": ["decode_1080", "decode_2160", "enc_h264_1080", "enc_h264_2160", "enc_hevc_1080", "enc_hevc_2160", "enc_av1_1080", "enc_av1_2160", "tm_vpp_1080", "tm_vpp_2160", "tm_ocl_1080", "tm_ocl_2160"]},
      "Capabilities": {
        "type": "object", "additionalProperties": false, "required": ["topology", "nodes", "lanes", "headroom", "enforcement", "mediaguard", "observed_at"],
        "properties": {
          "topology": {"type": "string", "enum": ["two_gpu", "a310_only", "uhd770_only", "single_other", "none", "unknown"]},
          "nodes": {"type": "array", "items": {"type": "object", "additionalProperties": false,
            "required": ["node_id", "render_node", "pci", "driver", "class", "d08_confirmed", "role", "health", "capacity"],
            "properties": {
              "node_id": {"type": "string", "description": "PCI-slot"}, "render_node": {"type": "string", "pattern": "^/dev/dri/renderD[0-9]+$"},
              "pci": {"type": "object", "additionalProperties": false, "required": ["vendor", "device"], "properties": {"vendor": {"type": "string"}, "device": {"type": "string"}}},
              "driver": {"type": "string"}, "class": {"type": "string", "enum": ["dg2_like", "adl_like", "other", "unknown"]},
              "d08_confirmed": {"type": "boolean"}, "role": {"type": "string", "enum": ["uhd770_class", "a310_class", "other", "disabled", null], "nullable": true},
              "health": {"type": "string", "enum": ["ok", "degraded", "down", "unknown"]},
              "capacity": {"type": "array", "items": {"type": "object", "additionalProperties": false,
                "required": ["work_class", "max_concurrent", "fps", "cpu_cores", "source", "measured_at"],
                "properties": {
                  "work_class": {"$ref": "#/components/schemas/WorkClass"}, "max_concurrent": {"type": "integer", "minimum": 0},
                  "max_concurrent_when_mg_active": {"type": "integer", "minimum": 0, "description": "BG-27 a: op de MediaGuard-node hooguit de helft; 1 zolang ongemeten"},
                  "fps": {"type": "number", "nullable": true}, "cpu_cores": {"type": "number", "nullable": true},
                  "source": {"type": "string", "enum": ["measured", "measured_with_mg_load", "default_unmeasured", "admin"]},
                  "measured_at": {"type": "string", "format": "date-time", "nullable": true}
                }}}
            }}},
          "lanes": {"type": "array", "items": {"type": "object", "additionalProperties": false, "required": ["lane_id", "node_id", "role", "live_running", "mg_running", "state"],
            "properties": {
              "lane_id": {"type": "string"}, "node_id": {"type": "string"}, "role": {"type": "string"}, "live_running": {"type": "integer", "minimum": 0},
              "mg_running": {"type": "integer", "nullable": true}, "state": {"type": "string", "enum": ["ok", "full", "degraded", "disabled", "unknown"]},
              "work_classes": {"type": "object", "additionalProperties": {"type": "integer", "minimum": 0}, "description": "S-G4-03: lopende transcodes van de laneplanner per werkklasse (onbekend = waargenomen zonder planner)"}
            }}},
          "headroom": {"type": "array", "items": {"type": "object", "additionalProperties": false, "required": ["work_class", "additional"],
            "properties": {"work_class": {"$ref": "#/components/schemas/WorkClass"}, "additional": {"type": "integer", "minimum": 0}}}},
          "enforcement": {"type": "string", "enum": ["wrapper", "core_patch", "none_stock_image"]},
          "mediaguard": {"type": "object", "additionalProperties": false, "required": ["reachable", "linked_to_this_server", "gpu_lane", "observed_at"],
            "properties": {
              "reachable": {"type": "boolean", "nullable": true}, "linked_to_this_server": {"type": "boolean", "nullable": true},
              "gpu_lane": {"type": "object", "additionalProperties": false, "required": ["running", "slots", "paused"],
                "properties": {"running": {"type": "integer", "nullable": true}, "slots": {"type": "integer", "nullable": true}, "paused": {"type": "boolean", "nullable": true}}},
              "occupancy": {"type": "string", "enum": ["known", "unknown"], "description": "B03-064: unknown = MediaGuard-bezetting onbekend, de MediaGuard-node is dan alleen overloop"},
              "conflict": {"type": "string", "enum": ["none", "conflict", "unknown"], "description": "G7: MediaGuard gebruikt een node die Jelly Leon niet als MediaGuard-node kent"},
              "observed_at": {"type": "string", "format": "date-time", "nullable": true}
            }},
          "observed_at": {"type": "string", "format": "date-time"}
        }
      },
      "TranscodeToewijzing": {
        "type": "object", "additionalProperties": false, "required": ["topology", "nodes", "confirm_d08"],
        "properties": {
          "topology": {"type": "string", "enum": ["two_gpu", "a310_only", "uhd770_only", "single_other", "none", "unknown"]},
          "nodes": {"type": "array", "maxItems": 8, "items": {"type": "object", "additionalProperties": false, "required": ["node_id", "pci_slot", "render_node", "role"],
            "properties": {"node_id": {"type": "string", "maxLength": 32}, "pci_slot": {"type": "string", "maxLength": 32}, "render_node": {"type": "string", "maxLength": 32},
              "role": {"type": "string", "enum": ["uhd770_class", "a310_class", "other", "disabled"]}}}},
          "confirm_d08": {"type": "boolean", "enum": [true]}
        }
      },
      "TranscodePlanVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["mode", "run_benchmarks"],
        "properties": {
          "mode": {"type": "string", "enum": ["hardware", "software_fallback"]}, "run_benchmarks": {"type": "boolean"},
          "mg_mode": {"type": "string", "enum": ["require_paused", "label_with_mg_load"], "description": "Standaard require_paused: de beheerder pauzeert MediaGuard zelf; Jelly Leon bedient MediaGuard nooit"}
        }
      },
      "TranscodeTaakId": {"type": "object", "additionalProperties": false, "required": ["job_id"], "properties": {"job_id": {"type": "string"}}},
      "TranscodeTaak": {
        "type": "object", "additionalProperties": false, "required": ["job_id", "state", "reason", "steps_done", "action", "proposal"],
        "properties": {
          "job_id": {"type": "string"}, "state": {"type": "string", "enum": ["running", "waiting_for_mediaguard", "done", "aborted", "failed"]},
          "reason": {"type": "string", "nullable": true}, "steps_done": {"type": "integer", "minimum": 0},
          "action": {"type": "object", "nullable": true, "additionalProperties": false, "required": ["kind", "target", "text_nl"],
            "properties": {"kind": {"type": "string", "enum": ["handmatig_in_mediaguard"]}, "target": {"type": "string"}, "text_nl": {"type": "string"}}},
          "proposal": {"type": "object", "nullable": true, "description": "Een SetupProposal zodra state done is"}
        }
      },
      "SetupProposal": {
        "type": "object", "additionalProperties": false,
        "required": ["proposal_id", "preview_hash", "mode", "topology", "diff", "benchmarks", "benchmark_label", "warnings", "d08_required", "d08_confirmed", "expires_at"],
        "properties": {
          "proposal_id": {"type": "string"}, "preview_hash": {"type": "string", "pattern": "^[0-9a-f]{64}$"},
          "mode": {"type": "string", "enum": ["hardware", "software_fallback"]},
          "topology": {"type": "string", "enum": ["two_gpu", "a310_only", "uhd770_only", "single_other", "none", "unknown"]},
          "diff": {"type": "object", "description": "per EncodingOptions-veld {before, after}; EncoderAppPathDisplay uitgesloten",
            "additionalProperties": {"type": "object", "additionalProperties": false, "required": ["before", "after"],
              "properties": {"before": {"type": "string", "nullable": true}, "after": {"type": "string"}}}},
          "benchmarks": {"type": "array", "items": {"type": "object", "additionalProperties": false, "required": ["node_id", "work_class", "max_concurrent", "source"],
            "properties": {"node_id": {"type": "string"}, "work_class": {"type": "string"}, "max_concurrent": {"type": "integer", "minimum": 0},
              "source": {"type": "string", "enum": ["measured", "measured_with_mg_load", "default_unmeasured", "admin"]}}}},
          "benchmark_label": {"type": "string", "enum": ["measured", "measured_with_mg_load", "none"]},
          "warnings": {"type": "array", "items": {"type": "string"}}, "d08_required": {"type": "boolean"}, "d08_confirmed": {"type": "boolean"},
          "expires_at": {"type": "string", "format": "date-time"}
        }
      },
      "TranscodeToepasVerzoek": {
        "type": "object", "additionalProperties": false, "required": ["proposal_id", "preview_hash"],
        "properties": {"proposal_id": {"type": "string", "maxLength": 64}, "preview_hash": {"type": "string", "maxLength": 64}}
      },
      "TranscodeToegepast": {
        "type": "object", "additionalProperties": false, "required": ["applied", "backup_id", "readback"],
        "properties": {
          "applied": {"type": "boolean", "enum": [true]}, "backup_id": {"type": "string"},
          "readback": {"type": "object", "additionalProperties": false, "required": ["fields", "equal"],
            "properties": {"fields": {"type": "object", "additionalProperties": {"type": "string", "nullable": true}}, "equal": {"type": "boolean"}}}
        }
      },
      "TranscodeTerugVerzoek": {"type": "object", "additionalProperties": false, "required": ["backup_id"], "properties": {"backup_id": {"type": "string", "maxLength": 64}}},
      "TranscodeTeruggezet": {
        "type": "object", "additionalProperties": false, "required": ["reverted", "readback"],
        "properties": {
          "reverted": {"type": "boolean", "enum": [true]},
          "readback": {"type": "object", "additionalProperties": false, "required": ["byte_equal"], "properties": {"byte_equal": {"type": "boolean", "description": "zonder EncoderAppPathDisplay"}}}
        }
      }
    }
    """;
}
