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
