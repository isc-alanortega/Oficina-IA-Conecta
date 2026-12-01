using Microsoft.AspNetCore.Mvc;
using OficinaIA.API.EngramaLevels.Domain.Interfaces;
using OficinaIA.Share.DtoModels.OficinaModulo;
using System.Threading.Tasks;

namespace OficinaIA.API.Controllers
{
    /// <summary>
    /// Controlador Engrama para el Escritorio de Firmas del Patrón, enlaces de correo y Puente Local hacia Azure.
    /// </summary>
    [ApiController]
    [Route("api/[controller]")]
    public class PropuestaController : ControllerBase
    {
        private readonly IOficinaDomain _domain;

        public PropuestaController(IOficinaDomain domain)
        {
            _domain = domain;
        }

        /// <summary>
        /// Consulta todas las propuestas / planes enviados por los agentes al Patrón.
        /// </summary>
        [HttpPost("PostGetPropuestas")]
        public async Task<IActionResult> PostGetPropuestas([FromBody] DtoGetPropuestas postModel)
        {
            var result = await _domain.GetPropuestasAsync(postModel);
            return result.IsSuccess ? Ok(result) : BadRequest(result);
        }

        /// <summary>
        /// Previsualiza en solo lectura una propuesta desde el link del correo en móvil sin consumir el token.
        /// </summary>
        [HttpPost("PostGetPorToken")]
        public async Task<IActionResult> PostGetPorToken([FromBody] DtoGetPropuestaPorToken postModel)
        {
            var result = await _domain.GetPropuestaPorTokenAsync(postModel);
            return result.IsSuccess ? Ok(result) : BadRequest(result);
        }

        /// <summary>
        /// Registra la firma del Patrón (Aprobar y Programar / Posponer / Rechazar) desde la Oficina o desde el Correo.
        /// </summary>
        [HttpPost("PostSaveDecisionPatron")]
        public async Task<IActionResult> PostSaveDecisionPatron([FromBody] DtoSaveDecisionPatron postModel)
        {
            var result = await _domain.SaveDecisionPatronAsync(postModel);
            return result.IsSuccess ? Ok(result) : BadRequest(result);
        }

        /// <summary>
        /// Obtiene el historial completo de versiones (v1, v2, v3...) del Plan Maestro de una solicitud.
        /// </summary>
        [HttpPost("PostGetVersionesPlan")]
        public async Task<IActionResult> PostGetVersionesPlan([FromBody] DtoGetVersionesPlan postModel)
        {
            var result = await _domain.GetVersionesPlanAsync(postModel);
            return result.IsSuccess ? Ok(result) : BadRequest(result);
        }

        /// <summary>
        /// Solicita una nueva versión refinada (vN -> vN+1) del Plan Maestro con cambios de Dirección,
        /// conservando las versiones anteriores como históricas inactivas (bActivo = 0).
        /// </summary>
        [HttpPost("PostSolicitarIteracionPlan")]
        [RequestSizeLimit(15_728_640)]
        public async Task<IActionResult> PostSolicitarIteracionPlan([FromBody] DtoSolicitarIteracionPlan postModel)
        {
            var result = await _domain.SolicitarIteracionPlanAsync(postModel);
            return result.IsSuccess ? Ok(result) : BadRequest(result);
        }

        /// <summary>
        /// Establece una versión específica del Plan Maestro como versión activa (bActivo = 1) y deshabilita las demás.
        /// </summary>
        [HttpPost("PostActivarVersionPlan")]
        public async Task<IActionResult> PostActivarVersionPlan([FromBody] DtoActivarVersionPlan postModel)
        {
            var result = await _domain.ActivarVersionPlanAsync(postModel);
            return result.IsSuccess ? Ok(result) : BadRequest(result);
        }

        /// <summary>
        /// Registra el resultado de las pruebas reales de Dirección:
        /// - bAprobarCierre = true: Cierra definitivamente el caso (COMPLETADO) y libera al agente a la Sala Recreativa.
        /// - bAprobarCierre = false: Devuelve el caso al agente (CORRIGIENDO_ERRORES) con el error SQL/compilación/UX encontrado.
        /// </summary>
        [HttpPost("PostResolverPruebasPatron")]
        [RequestSizeLimit(15_728_640)]
        public async Task<IActionResult> PostResolverPruebasPatron([FromBody] DtoResolverPruebasPatron postModel)
        {
            var result = await _domain.ResolverPruebasPatronAsync(postModel);
            return result.IsSuccess ? Ok(result) : BadRequest(result);
        }

        /// <summary>
        /// Realiza una consulta rápida en modo 100% Solo Lectura al agente en guardia sobre una solicitud,
        /// sin cambiar su estatus ni devolverla a programación en worktree (soporta capturas de pantalla).
        /// </summary>
        [HttpPost("PostPreguntarAgentePropuesta")]
        [RequestSizeLimit(15_728_640)]
        public async Task<IActionResult> PostPreguntarAgentePropuesta([FromBody] DtoPreguntarAgentePropuesta postModel)
        {
            var result = await _domain.PreguntarAgentePropuestaAsync(postModel);
            return result.IsSuccess ? Ok(result) : BadRequest(result);
        }

        /// <summary>
        /// Sirve de forma segura las capturas de pantalla (PNG/JPEG/WEBP) adjuntas a un folio.
        /// </summary>
        [HttpGet("ArchivoAdjunto/{folio}/{archivo}")]
        public async Task<IActionResult> GetArchivoAdjunto([FromRoute] string folio, [FromRoute] string archivo)
        {
            var (bytes, contentType) = await _domain.ObtenerArchivoAdjuntoAsync(folio, archivo);
            if (bytes == null || bytes.Length == 0)
                return NotFound();

            Response.Headers["X-Content-Type-Options"] = "nosniff";
            Response.Headers["Content-Security-Policy"] = "default-src 'none'; img-src 'self'";
            Response.Headers["Cache-Control"] = "private, max-age=604800, immutable";
            return File(bytes, contentType);
        }

        /// <summary>
        /// Reclamo atómico de tareas aprobadas desde el Puente Local de la PC de Alan cuando OficinaIA corre en Azure.
        /// </summary>
        [HttpPost("PostReclamarTrabajoBridge")]
        public async Task<IActionResult> PostReclamarTrabajoBridge([FromBody] DtoBridgeLatido postModel)
        {
            var result = await _domain.ReclamarTrabajoBridgeAsync(postModel);
            return Ok(result);
        }

        /// <summary>
        /// Reporta desde la PC de Alan hacia Azure el resultado del worktree y compilación.
        /// </summary>
        [HttpPost("PostReportarResultadoBridge")]
        public async Task<IActionResult> PostReportarResultadoBridge([FromBody] DtoBridgeReporteEjecucion postModel)
        {
            var result = await _domain.ReportarResultadoBridgeAsync(postModel);
            return result.IsSuccess ? Ok(result) : BadRequest(result);
        }

        /// <summary>
        /// Registra latido (heartbeat) del Puente Local de la PC de Alan hacia el App Service en Azure.
        /// </summary>
        [HttpPost("PostLatidoBridge")]
        public async Task<IActionResult> PostLatidoBridge([FromBody] DtoBridgeLatido postModel)
        {
            var result = await _domain.RegistrarLatidoBridgeAsync(postModel);
            return result.IsSuccess ? Ok(result) : BadRequest(result);
        }
    }
}
