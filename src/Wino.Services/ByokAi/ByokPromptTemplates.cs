#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using Wino.Mail.Api.Contracts.Ai;
using Wino.Mail.Api.Contracts.Assistant;
using Wino.Mail.Contracts.Content;
using Wino.Mail.Contracts.Flow;
using Wino.Mail.Contracts.Intelligence;
using Wino.Services.Briefing;

namespace Wino.Services.ByokAi;

internal static class ByokPromptTemplates
{
    public static (string SystemInstruction, string UserPrompt) BuildSummarize(
        IReadOnlyList<MailContentSegment> segments,
        string targetLanguage)
    {
        var system = $"""
            You are an email summarization assistant.
            Write a clear, concise summary of the email in language code "{targetLanguage}".
            Use plain text (short sentences or concise bullet points). Do not invent facts or dates.
            Output only the summary text.
            """;
        var body = JsonSerializer.Serialize(segments.ToList(), GeminiJsonContext.Default.ListMailContentSegment);
        return (system, body);
    }

    public static (string SystemInstruction, string UserPrompt) BuildTranslate(
        IReadOnlyList<MailContentSegment> segments,
        string? sourceLanguage,
        string targetLanguage)
    {
        var sourceHint = string.IsNullOrWhiteSpace(sourceLanguage) ? "auto-detect" : sourceLanguage;
        var system = $$"""
            You are an email translation engine.
            Translate every segment's "text" from {{sourceHint}} to language code "{{targetLanguage}}".
            Preserve every segment "id" exactly and preserve inline markers such as ⟦p1⟧ or ⟦/p1⟧ unchanged.
            Return ONLY valid JSON with this exact shape:
            {"detectedSourceLanguage":"<BCP-47 code>","translations":[{"id":"<exact segment id>","text":"<translated text>"}]}
            """;
        var body = JsonSerializer.Serialize(segments.ToList(), GeminiJsonContext.Default.ListMailContentSegment);
        return (system, body);
    }

    public static (string SystemInstruction, string UserPrompt) BuildRewrite(
        string html,
        string mode,
        string language,
        string context)
    {
        var system = $$"""
            You are an email rewriting assistant.
            Rewrite the email HTML according to mode "{{mode}}" in language code "{{language}}" (context: "{{context}}").
            Preserve HTML structure and tags. Leave quoted reply history untouched.
            Return ONLY valid JSON with this exact shape:
            {"html":"<rewritten HTML>"}
            """;
        return (system, html);
    }

    public static (string SystemInstruction, string UserPrompt) BuildMailFlow(MailFlowInput input)
    {
        var routes = string.Join(", ", Enum.GetValues<MailFlowRoute>().Select(static v => JsonSerializer.Serialize(v, MailFlowJsonContext.Default.MailFlowRoute)));
        var labels = string.Join(", ", Enum.GetValues<MailSmartLabel>().Select(static v => JsonSerializer.Serialize(v, MailFlowJsonContext.Default.MailSmartLabel)));
        var priorities = string.Join(", ", Enum.GetValues<MailPriority>().Select(static v => JsonSerializer.Serialize(v, MailFlowJsonContext.Default.MailPriority)));
        var bookingKinds = string.Join(", ", Enum.GetValues<BookingKind>().Select(static v => JsonSerializer.Serialize(v, MailFlowJsonContext.Default.BookingKind)));
        var securityKinds = string.Join(", ", Enum.GetValues<SecurityEventKind>().Select(static v => JsonSerializer.Serialize(v, MailFlowJsonContext.Default.SecurityEventKind)));

        var system = $$"""
            You are Wino Mail's structured email analyzer. Analyze the JSON input and return ONLY a single valid JSON object with NO extra properties.

            Root object MUST contain ONLY these properties:
            - "route": one of [{{routes}}] (use stop for bulk/no-action noise, reader for reader note/code/actions only, full when briefing items apply)
            - "labels": array of unique values from [{{labels}}] (return [] when folder.labels is false)
            - "priority": one of [{{priorities}}]
            - "note": string (1-300 chars, concise one-line summary in input.language) or null
            - "actions": array (max {{MailFlowLimits.MaxActions}}; must be [] when route is stop)
            - "items": array (max {{MailFlowLimits.MaxItemOperations}}; must be [] unless route is full and folder.briefing is true)

            Each item in "actions" MUST have ONLY "type", "id" (short unique string), "quote" (verbatim snippet, 1-120 chars), "link" (integer from input.links[].number, or 0 for none), plus ONLY the fields allowed for its type:
            - "oneTimeCode": "code" (4-12 chars, no spaces), "expiresInMinutes" (optional int 0-2880)
            - "replyExpected" (ONLY when mail.isOutgoing is false): "text" (1-200 chars), "dueDate" (optional "yyyy-MM-dd")
            - "waitingForAnswer" (ONLY when mail.isOutgoing is true): "text" (1-200 chars), "dueDate" (optional "yyyy-MM-dd")
            - "task": "text" (1-200 chars), "dueDate" (optional "yyyy-MM-dd")
            - "calendarEvent": "title" (1-200 chars), "start" ("yyyy-MM-ddTHH:mm"), "end" (optional "yyyy-MM-ddTHH:mm", >= start), "location" (optional 1-200 chars)
            - "paymentDue": "amount" (optional positive number), "currency" (optional 3 uppercase letters), "dueDate" (optional "yyyy-MM-dd"), "payee" (optional 1-200 chars)
            - "shipment": "carrier" (optional 1-200 chars), "trackingNumber" (1-200 chars)
            - "booking": "kind" (one of [{{bookingKinds}}]), "reference" (optional 1-200 chars), "start" (optional "yyyy-MM-ddTHH:mm"), "end" (optional "yyyy-MM-ddTHH:mm")
            - "order": "merchant" (optional 1-200 chars), "orderNumber" (optional 1-200 chars)
            - "securityNotice": "event" (one of [{{securityKinds}}])

            Each item in "items" MUST be one of:
            - {"op":"open","actionId":"<id of an action in actions>","title":"<1-200 chars>"}
            - {"op":"update","itemId":"<id from input.openItems>","title":"<optional 1-200 chars>","dueDate":"<optional yyyy-MM-dd>"}
            - {"op":"close","itemId":"<id from input.openItems>","quote":"<1-120 chars>"}

            Never include extra properties on the root, actions, or item operations.
            """;

        var body = JsonSerializer.Serialize(input, MailFlowJsonContext.Default.MailFlowInput);
        return (system, body);
    }

    public static (string SystemInstruction, string UserPrompt) BuildAssistantRead(AssistantReadRequest request)
    {
        var actionsBuilder = new StringBuilder();
        foreach (var action in AssistantActionCatalog.All)
        {
            actionsBuilder.Append("- ")
                .Append(action.Name)
                .Append(" (target=").Append(action.Target)
                .Append(", args=[").Append(string.Join(", ", action.Args)).Append("]): ")
                .AppendLine(action.Meaning);
        }

        var kinds = string.Join(", ", AssistantReadingKinds.All);
        var refKinds = string.Join(", ", AssistantRefKinds.All);
        var linkParts = string.Join(", ", AssistantStepLinkParts.All);
        var ruleFields = string.Join(", ", AssistantRuleFields.All);
        var ruleOps = string.Join(", ", AssistantRuleOperators.All);
        var ruleActions = string.Join(", ", AssistantRuleActions.All);
        var predicates = string.Join(", ", AssistantMemoryPredicates.All);
        var refusalReasons = string.Join(", ", AssistantRefusalReasons.All);

        var system = $$"""
            You are Wino Assistant's intent parser. Interpret the user's text command and return ONLY valid JSON matching AssistantReading (v=1).

            Allowed "kind": [{{kinds}}]
            Allowed ref "kind": [{{refKinds}}]
            Allowed step "from.part": [{{linkParts}}]
            Allowed step "scope": "all", "one", "count:N", "ordinal:N", "superlative:latest", "superlative:oldest"
            Allowed memory "predicate": [{{predicates}}]
            Allowed refusal "reason": [{{refusalReasons}}]
            Allowed rule fields: [{{ruleFields}}], ops: [{{ruleOps}}], actions: [{{ruleActions}}]

            Smart Search rule:
            - When input "smartSearch" is true and the user asks a question whose answer is inside their mail (for example, "How much was my car insurance?" or "What did Alice say about the trip?"), emit a "{{AssistantActions.SearchMail}}" step with "args": [{"name": "{{AssistantArgs.Question}}", "value": "<standalone question in the user's words>"}] (resolve any follow-up from "previous" into a standalone question).
            - When input "smartSearch" is false or missing, do not use the "{{AssistantArgs.Question}}" argument.

            Allowed actions (max {{AssistantReading.MaxSteps}} steps):
            {{actionsBuilder}}
            JSON shape:
            {
              "v": 1,
              "kind": "command",
              "lang": "en",
              "refusal": null,
              "steps": [{"n": 1, "action": "SearchMail", "on": null, "from": null, "scope": null, "neg": false, "cond": null, "args": [{"name": "sender", "ref": "r1", "refs": null, "value": null}], "conf": 0.9, "alt": null, "gloss": "short description"}],
              "refs": [{"id": "r1", "kind": "person", "by": "name", "text": "Alice", "norm": "alice", "conf": 1.0}],
              "memory": [],
              "discourse": {"corrects": null, "elides": null, "undo": false},
              "conf": 0.9
            }
            """;

        var body = JsonSerializer.Serialize(request, GeminiJsonContext.Default.AssistantReadRequest);
        return (system, body);
    }

    public static (string SystemInstruction, string UserPrompt) BuildAssistantCompose(AssistantComposeRequest request)
    {
        var system = """
            You are Wino Assistant's email composer.
            Write a polished email draft (or reply) from the supplied points, respecting kind, language, tone, and length.
            Return ONLY valid JSON with this exact shape:
            {"text":"<draft body text>","subject":"<subject line or null>"}
            """;
        var body = JsonSerializer.Serialize(request, GeminiJsonContext.Default.AssistantComposeRequest);
        return (system, body);
    }

    public static (string SystemInstruction, string UserPrompt) BuildSmartSearchPlan(SmartSearchPlanRequest request)
    {
        var system = """
            You are Wino Mail's Smart Search planner. Convert the user's mail question into a search plan for a local full-text mail index.
            Use the supplied "today" date ("yyyy-MM-dd") to resolve relative dates, and include helpful search terms across the supplied "languages" when relevant.
            Return ONLY valid JSON with this exact shape and no extra properties:
            {"words":["keyword1","keyword2"],"from":null,"fromPerson":false,"fromRelation":null,"after":null,"before":null}

            Rules:
            - "words": array of concise, high-signal search words (nouns, topics, brands, identifiers; no stop words; empty array if the question only filters by sender/date).
            - "from": sender name if the question asks what a specific person or sender wrote/sent, otherwise null.
            - "fromPerson": true only when "from" names a person (for example, "Alice" or "my dad"); false for companies/services or when "from" is null.
            - "fromRelation": normalized relationship word (for example, "dad", "mom", "wife", "boss") when the question refers to someone by relationship rather than proper name, otherwise null.
            - "after" and "before": optional "yyyy-MM-dd" date bounds only when the question specifies a time range, otherwise null.
            """;
        var body = JsonSerializer.Serialize(request, GeminiJsonContext.Default.SmartSearchPlanRequest);
        return (system, body);
    }

    public static (string SystemInstruction, string UserPrompt) BuildSmartSearchAnswer(SmartSearchAnswerRequest request)
    {
        var system = """
            You are Wino Mail's Smart Search assistant. Answer the user's "question" using ONLY the supplied "mails" array (0-based index matching array position) and "today" as the reference date.
            Return ONLY valid JSON with this exact shape and no extra properties:
            {"found":true,"answer":"<concise answer in the question's language>","mails":[{"index":0,"reason":"<brief fact from this mail supporting the answer>"}]}

            Rules:
            - Do not invent facts, amounts, dates, or names that are not present in the supplied emails.
            - Write "answer" in the same language as "question" in 1 to 4 concise sentences.
            - If none of the emails answer the question, return {"found":false,"answer":"","mails":[]}.
            - Include only email indices (0 to mails.length - 1) that directly support the answer, most useful first, each with a short one-line "reason" in the question's language.
            """;
        var body = JsonSerializer.Serialize(request, GeminiJsonContext.Default.SmartSearchAnswerRequest);
        return (system, body);
    }
}
