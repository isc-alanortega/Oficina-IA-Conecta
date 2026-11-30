using OficinaIA.API.EngramaLevels.Infrastructure.Entity.OficinaModulo;
using OficinaIA.API.EngramaLevels.Infrastructure.Interfaces;
using System;
using System.Net;
using System.Net.Mail;
using System.Threading.Tasks;

namespace OficinaIA.API.Services
{
    /// <summary>
    /// Servicio de correo ejecutivo al Patrón reutilizando las credenciales SMTP Brevo ya configuradas en [GCIA].[Parametros].
    /// </summary>
    public class BossSmtpNotificationService
    {
        private readonly IOficinaRepository _repo;

        public BossSmtpNotificationService(IOficinaRepository repo)
        {
            _repo = repo;
        }

        public async Task<(bool Ok, string Message)> EnviarPropuestaAlPatronAsync(
            string emailPatron,
            string nombrePatron,
            string urlPublicaBase,
            string folio,
            string nombreAgente,
            string proyecto,
            string categoria,
            string severidad,
            string titulo,
            string resumenEjecutivo,
            string tokenPlano)
        {
            if (string.IsNullOrWhiteSpace(emailPatron))
                return (false, "Aún no se ha configurado el correo del Patrón en OficinaIA.");

            var smtp = await _repo.GetParametrosSmtpAsync();
            if (smtp == null || string.IsNullOrWhiteSpace(smtp.vchHost) || string.IsNullOrWhiteSpace(smtp.vchUser))
                return (false, "No se encontraron credenciales SMTP Brevo activas en GCIA.Parametros.");

            var baseUrl = (urlPublicaBase ?? "http://localhost:5180").TrimEnd('/');
            var linkAprobar = $"{baseUrl}/aprobacion-patron/{Uri.EscapeDataString(tokenPlano)}?accion=APROBADO_EN_COLA";
            var linkRevisar = $"{baseUrl}/aprobacion-patron/{Uri.EscapeDataString(tokenPlano)}?accion=REVISAR";
            var linkRechazar = $"{baseUrl}/aprobacion-patron/{Uri.EscapeDataString(tokenPlano)}?accion=RECHAZADO";

            var badgeColor = severidad.ToUpperInvariant() switch
            {
                "CRITICA" => "#DC2626",
                "ALTA" => "#EA580C",
                "MEDIA" => "#D97706",
                _ => "#2563EB"
            };

            var html = $@"
<div style='font-family:-apple-system,BlinkMacSystemFont,Segoe UI,Inter,Arial,sans-serif;max-width:640px;margin:0 auto;background:#0B1020;color:#F8FAFC;border-radius:18px;overflow:hidden;border:1px solid rgba(255,255,255,0.14);'>
  <div style='background:linear-gradient(135deg,#151F38,#0B1020);padding:24px 28px;border-bottom:1px solid rgba(255,255,255,0.10);'>
    <span style='background:{badgeColor};color:#fff;padding:4px 11px;border-radius:999px;font-size:11px;font-weight:700;letter-spacing:0.5px;'>{severidad} · {categoria}</span>
    <h2 style='margin:12px 0 4px;font-size:20px;color:#FFFFFF;letter-spacing:-0.02em;'>Solicitud para {WebUtility.HtmlEncode(nombrePatron)}</h2>
    <p style='margin:0;font-size:13px;color:#94A3B8;'>Folio <strong>{folio}</strong> · Agente: <strong>{WebUtility.HtmlEncode(nombreAgente)}</strong> (+ Estratega IA) · Proyecto: <strong>{WebUtility.HtmlEncode(proyecto)}</strong></p>
  </div>
  <div style='padding:24px 28px;background:#111827;'>
    <h3 style='margin:0 0 10px;font-size:17px;color:#F8FAFC;'>{WebUtility.HtmlEncode(titulo)}</h3>
    <p style='margin:0 0 20px;font-size:14px;line-height:1.6;color:#CBD5E1;white-space:pre-line;'>{WebUtility.HtmlEncode(resumenEjecutivo)}</p>
    <div style='text-align:center;margin:26px 0 14px;'>
      <a href='{linkAprobar}' style='display:inline-block;background:#0A84FF;color:#FFFFFF;font-weight:700;text-decoration:none;padding:11px 20px;border-radius:12px;margin:4px;'>Aprobar y Ejecutar</a>
      <a href='{linkRevisar}' style='display:inline-block;background:#1E293B;color:#F8FAFC;border:1px solid rgba(255,255,255,0.16);font-weight:600;text-decoration:none;padding:11px 18px;border-radius:12px;margin:4px;'>Abrir en Bandeja</a>
      <a href='{linkRechazar}' style='display:inline-block;background:rgba(255,69,58,0.18);color:#FCA5A5;border:1px solid rgba(255,69,58,0.4);font-weight:600;text-decoration:none;padding:11px 18px;border-radius:12px;margin:4px;'>Rechazar</a>
    </div>
    <p style='margin:18px 0 0;font-size:11px;color:#64748B;text-align:center;'>Conecta Software Oficina · Ecosistema Engrama · Los cambios SQL quedan pendientes para revisión personal.</p>
  </div>
</div>";

            var asunto = $"[Conecta Software Oficina · {severidad}] {proyecto}: {titulo} ({folio})";
            return await EnviarSmtpAsync(smtp, emailPatron, asunto, html);
        }

        public async Task<(bool Ok, string Message)> EnviarNotificacionEjecucionListaAsync(
            string emailPatron,
            string folio,
            string proyecto,
            string titulo,
            string ramaGit,
            string rutaSqlPendiente,
            bool compilacionExitosa,
            string resumen)
        {
            if (string.IsNullOrWhiteSpace(emailPatron))
                return (false, "Sin correo del Patrón.");

            var smtp = await _repo.GetParametrosSmtpAsync();
            if (smtp == null || string.IsNullOrWhiteSpace(smtp.vchHost))
                return (false, "Sin SMTP configurado.");

            var color = compilacionExitosa ? "#30D158" : "#FF453A";
            var estadoTxt = compilacionExitosa ? "ENTREGA COMPLETADA Y COMPILADA (0 ERRORES)" : "ATENCIÓN REQUERIDA EN WORKTREE";

            var html = $@"
<div style='font-family:Segoe UI,Arial,sans-serif;max-width:620px;margin:0 auto;background:#0F172A;color:#F8FAFC;border-radius:14px;padding:24px;border:1px solid #334155;'>
  <h2 style='margin:0 0 8px;color:{color};font-size:18px;'>{estadoTxt}</h2>
  <p style='margin:0 0 14px;color:#94A3B8;font-size:13px;'>Folio: <strong>{folio}</strong> • Proyecto: <strong>{WebUtility.HtmlEncode(proyecto)}</strong></p>
  <p style='font-size:15px;font-weight:700;margin:0 0 10px;'>{WebUtility.HtmlEncode(titulo)}</p>
  <p style='font-size:13px;color:#CBD5E1;line-height:1.5;white-space:pre-line;'>{WebUtility.HtmlEncode(resumen)}</p>
  <div style='background:#1E293B;padding:12px 16px;border-radius:8px;margin-top:14px;font-size:12px;color:#E2E8F0;'>
    <div><strong>Rama Git aislada:</strong> {WebUtility.HtmlEncode(ramaGit)}</div>
    <div><strong>Script SQL pendiente:</strong> {WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(rutaSqlPendiente) ? "No requirió cambios SQL" : rutaSqlPendiente)}</div>
  </div>
</div>";

            return await EnviarSmtpAsync(smtp, emailPatron, $"[OficinaIA Listo] {proyecto} — {folio}", html);
        }

        private static async Task<(bool Ok, string Message)> EnviarSmtpAsync(spGetParametrosSmtp.Result cfg, string destinatario, string asunto, string html)
        {
            try
            {
                using var client = new SmtpClient(cfg.vchHost, cfg.iPort > 0 ? cfg.iPort : 587)
                {
                    EnableSsl = true,
                    DeliveryMethod = SmtpDeliveryMethod.Network,
                    UseDefaultCredentials = false,
                    Credentials = new NetworkCredential(cfg.vchUser, cfg.vchPassword)
                };

                var fromEmail = string.IsNullOrWhiteSpace(cfg.vchFromEmail) ? cfg.vchUser : cfg.vchFromEmail;
                using var mail = new MailMessage
                {
                    From = new MailAddress(fromEmail, "Conecta Software Oficina — Tus Agentes IA"),
                    Subject = asunto,
                    Body = html,
                    IsBodyHtml = true
                };
                mail.To.Add(destinatario.Trim());
                await client.SendMailAsync(mail);
                return (true, "Correo enviado al Patrón exitosamente.");
            }
            catch (Exception ex)
            {
                return (false, $"Error SMTP: {ex.Message}");
            }
        }
    }
}
