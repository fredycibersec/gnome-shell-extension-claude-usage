// SPDX-License-Identifier: GPL-2.0-or-later
using System.Collections.Generic;
using System.Globalization;

namespace ClaudeUsageTray;

/// <summary>
/// User-visible text. English is the key; Spanish is used when the Windows display language is Spanish.
/// To add a language, add a dictionary and pick it in <see cref="Table"/>.
/// </summary>
public static class Strings
{
    static readonly Dictionary<string, string> Es = new()
    {
        ["{0} · {1} · {2} req."] = "{0} · {1} · {2} pet.",
        ["{0} · {1} · {2} tokens · {3} requests"] = "{0} · {1} · {2} tokens · {3} peticiones",
        ["{0} · {1} req."] = "{0} · {1} pet.",
        ["{0} h ago"] = "hace {0} h",
        ["{0} min"] = "{0} min",
        ["{0} min ago"] = "hace {0} min",
        ["{0} pts ahead of pace"] = "{0} pts por encima del ritmo",
        ["{0} pts below pace"] = "{0} pts por debajo del ritmo",
        ["{0} — showing the last data ({1})"] = "{0} — se muestran los últimos datos ({1})",
        ["30 days"] = "30 días",
        ["7 days"] = "7 días",
        ["About (v{0})"] = "Acerca de (v{0})",
        ["API price table of {0}"] = "Tabla de precios de la API del {0}",
        ["API query disabled"] = "Consulta a la API desactivada",
        ["BY MODEL · 30 DAYS"] = "POR MODELO · 30 DÍAS",
        ["BY PROJECT · 30 DAYS"] = "POR PROYECTO · 30 DÍAS",
        ["Cache read"] = "Lectura de caché",
        ["Cache write"] = "Escritura en caché",
        ["Cannot reach api.anthropic.com ({0})"] = "No se puede conectar con api.anthropic.com ({0})",
        ["Daily cost, 30 days"] = "Coste diario, 30 días",
        ["Daily cost, 30 days · max. {0} ({1})"] = "Coste diario, 30 días · máx. {0} ({1})",
        ["Download price updates"] = "Descargar actualizaciones de precios",
        ["Error reading the local logs: {0}"] = "Error al leer los registros locales: {0}",
        ["Even pace: share of the window already elapsed"] = "Ritmo constante: parte de la ventana ya transcurrida",
        ["Exit"] = "Salir",
        ["Extra usage (month)"] = "Uso adicional (mes)",
        ["HTTP error {0} querying usage"] = "Error HTTP {0} al consultar el uso",
        ["Input"] = "Entrada",
        ["Invalid response from the usage API"] = "Respuesta no válida de la API de uso",
        ["just now"] = "ahora mismo",
        ["Last hour {0} · last 5 h {1} · yesterday {2}"] = "Última hora {0} · últimas 5 h {1} · ayer {2}",
        ["Loading…"] = "Cargando…",
        ["never"] = "nunca",
        ["No Claude Code credentials found (sign in with `claude`)"] =
            "No se encuentran las credenciales de Claude Code (inicia sesión con `claude`)",
        ["No known price: {0}"] = "Sin precio conocido: {0}",
        ["Not allowed to query usage (403)"] = "Sin permiso para consultar el uso (403)",
        ["No usage in this window"] = "Sin uso en esta ventana",
        ["Output"] = "Salida",
        ["PLAN LIMITS"] = "LÍMITES DEL PLAN",
        ["real spend beyond the plan"] = "gasto real por encima del plan",
        ["Refresh every"] = "Actualizar cada",
        ["Refresh now"] = "Actualizar ahora",
        ["resets in {0}"] = "se reinicia en {0}",
        ["resetting…"] = "reiniciando…",
        ["Session"] = "Sesión",
        ["Session (5 h)"] = "Sesión (5 h)",
        ["Show percentage in the icon"] = "Mostrar el porcentaje en el icono",
        ["spend limit reached"] = "límite de gasto alcanzado",
        ["Start with Windows"] = "Iniciar con Windows",
        ["The Claude Code token has expired: open `claude` to renew it"] =
            "El token de Claude Code ha caducado: abre `claude` para renovarlo",
        ["This month"] = "Este mes",
        ["today"] = "hoy",
        ["Today"] = "Hoy",
        ["Today by hour · {0}"] = "Hoy por horas · {0}",
        ["Token rejected (401): open `claude` to renew the session"] =
            "Token rechazado (401): abre `claude` para renovar la sesión",
        ["TOKENS · 30 DAYS · {0}"] = "TOKENS · 30 DÍAS · {0}",
        ["Too many requests (429): will retry later"] = "Demasiadas peticiones (429): se reintentará más tarde",
        ["Total recorded {0} · {1} tokens"] = "Total registrado {0} · {1} tokens",
        ["Updated {0}"] = "Actualizado {0}",
        ["Updating…"] = "Actualizando…",
        ["USAGE · API-EQUIVALENT COST (USD)"] = "USO · COSTE EQUIVALENTE EN API (USD)",
        ["Usage on claude.ai"] = "Uso en claude.ai",
        ["Weekly"] = "Semanal",
        ["Weekly {0}"] = "Semanal {0}",
    };

    static readonly Dictionary<string, string>? Table =
        CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es" ? Es : null;

    public static string T(string english) =>
        Table != null && Table.TryGetValue(english, out var t) ? t : english;

    public static string F(string english, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, T(english), args);
}
