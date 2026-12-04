using Microsoft.AspNetCore.Mvc;
using OficinaIA.API.EngramaLevels.Domain.Interfaces;
using OficinaIA.Share.DtoModels.OficinaModulo;
using System.Threading.Tasks;

namespace OficinaIA.API.Controllers
{
    /// <summary>
    /// Controlador Engrama para Conecta Software Oficina (Mapa 3D, Órdenes Directas del Patrón y Patrullaje).
    /// </summary>
    [ApiController]
    [Route("api/[controller]")]
    public class OficinaController : ControllerBase
    {
        private readonly IOficinaDomain _domain;

        public OficinaController(IOficinaDomain domain)
        {
            _domain = domain;
        }

        [HttpPost("PostGetEstado")]
        public async Task<IActionResult> PostGetEstado([FromBody] DtoGetEstadoOficina postModel)
        {
            var result = await _domain.GetSnapshotOficinaAsync(postModel);
            return result.IsSuccess ? Ok(result) : BadRequest(result);
        }

        [HttpPost("PostSaveConfiguracion")]
        public async Task<IActionResult> PostSaveConfiguracion([FromBody] DtoSaveConfiguracionOficina postModel)
        {
            var result = await _domain.SaveConfiguracionAsync(postModel);
            return result.IsSuccess ? Ok(result) : BadRequest(result);
        }

        [HttpPost("PostSaveAgente")]
        public async Task<IActionResult> PostSaveAgente([FromBody] DtoSaveConfigAgente postModel)
        {
            var result = await _domain.SaveConfigAgenteAsync(postModel);
            return result.IsSuccess ? Ok(result) : BadRequest(result);
        }

        [HttpPost("PostForzarPatrulla")]
        public async Task<IActionResult> PostForzarPatrulla([FromBody] DtoForzarPatrulla postModel)
        {
            var result = await _domain.ForzarPatrullaAsync(postModel);
            return result.IsSuccess ? Ok(result) : BadRequest(result);
        }

        /// <summary>
        /// Envía una Orden Directa de Alan (El Patrón) a un agente específico para generar un Plan Maestro
        /// o ejecutarlo en Modo Turbo siguiendo Metodología Engrama y PlantillaPWA.
        /// </summary>
        [HttpPost("PostAsignarOrdenPatron")]
        [RequestSizeLimit(15_728_640)]
        public async Task<IActionResult> PostAsignarOrdenPatron([FromBody] DtoOrdenDirectaPatron postModel)
        {
            var result = await _domain.AsignarOrdenDirectaPatronAsync(postModel);
            return result.IsSuccess ? Ok(result) : BadRequest(result);
        }

        [HttpPost("PostIniciarIncubacion")]
        [RequestSizeLimit(15_728_640)]
        public async Task<IActionResult> PostIniciarIncubacion([FromBody] DtoIniciarIncubacion postModel)
        {
            var result = await _domain.IniciarIncubacionAsync(postModel);
            return result.IsSuccess ? Ok(result) : BadRequest(result);
        }

        [HttpPost("PostResponderIncubacion")]
        [RequestSizeLimit(15_728_640)]
        public async Task<IActionResult> PostResponderIncubacion([FromBody] DtoResponderIncubacion postModel)
        {
            var result = await _domain.ResponderIncubacionAsync(postModel);
            return result.IsSuccess ? Ok(result) : BadRequest(result);
        }

        [HttpPost("PostActualizarActaIncubacion")]
        public async Task<IActionResult> PostActualizarActaIncubacion([FromBody] DtoActualizarActaIncubacion postModel)
        {
            var result = await _domain.ActualizarActaIncubacionAsync(postModel);
            return result.IsSuccess ? Ok(result) : BadRequest(result);
        }

        [HttpPost("PostFundarProyectoIncubado")]
        public async Task<IActionResult> PostFundarProyectoIncubado([FromBody] DtoFundarProyectoIncubado postModel)
        {
            var result = await _domain.FundarProyectoIncubadoAsync(postModel);
            return result.IsSuccess ? Ok(result) : BadRequest(result);
        }
    }
}
