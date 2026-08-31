using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ProductApp.Data;
using ProductApp.Models;

namespace ProductApp.Controllers
{
    [Authorize] // requires a valid JWT (read from the access_token cookie, see Program.cs)
    public class ProductsController : Controller
    {
        private readonly AppDbContext _db;

        public ProductsController(AppDbContext db)
        {
            _db = db;
        }

        // GET /Products  -> full page shell + initial table
        public async Task<IActionResult> Index()
        {
            var products = await _db.Products.AsNoTracking().OrderBy(p => p.Id).ToListAsync();
            return View(products);
        }

        // GET /Products/Rows  -> htmx partial refresh of just the table body
        [HttpGet]
        public async Task<IActionResult> Rows()
        {
            var products = await _db.Products.AsNoTracking().OrderBy(p => p.Id).ToListAsync();
            return PartialView("_ProductRows", products);
        }

        // GET /Products/CreateForm -> htmx swaps this in for the "Add Product" row
        [HttpGet]
        public IActionResult CreateForm()
        {
            return PartialView("_ProductForm", new Product());
        }

        // POST /Products -> creates, then returns the refreshed table body
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Product product)
        {
            if (!ModelState.IsValid)
            {
                // The success path targets #product-rows (it swaps in the whole
                // refreshed list), but on failure we want to redisplay just the
                // form-with-errors in place of itself — so override the swap
                // target for this response via the HX-Retarget/HX-Reswap headers.
                // htmx 4's default responseHandling only swaps 2xx/3xx bodies,
                // so this must come back as 200 (not 4xx) for the errors to render.
                Response.Headers["HX-Retarget"] = "#new-product-row";
                Response.Headers["HX-Reswap"] = "outerHTML";
                return PartialView("_ProductForm", product);
            }

            _db.Products.Add(product);
            await _db.SaveChangesAsync();

            var products = await _db.Products.AsNoTracking().OrderBy(p => p.Id).ToListAsync();
            return PartialView("_ProductRowsAfterCreate", products);
        }

        // GET /Products/5/EditForm -> htmx swaps one row for its edit form
        [HttpGet("Products/{id:int}/EditForm")]
        public async Task<IActionResult> EditForm(int id)
        {
            var product = await _db.Products.FindAsync(id);
            if (product is null) return NotFound();
            return PartialView("_ProductForm", product);
        }

        // PUT /Products/5 -> updates, returns the single refreshed row
        [HttpPut("Products/{id:int}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Product product)
        {
            if (id != product.Id) return BadRequest();

            if (!ModelState.IsValid)
            {
                return PartialView("_ProductForm", product);
            }

            _db.Products.Update(product);
            await _db.SaveChangesAsync();

            return PartialView("_ProductRow", product);
        }

        // GET /Products/5/Row -> used to cancel an edit and revert to the display row
        [HttpGet("Products/{id:int}/Row")]
        public async Task<IActionResult> Row(int id)
        {
            var product = await _db.Products.FindAsync(id);
            if (product is null) return NotFound();
            return PartialView("_ProductRow", product);
        }

        // DELETE /Products/5 -> deletes, returns empty content so htmx removes the row
        [HttpDelete("Products/{id:int}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            var product = await _db.Products.FindAsync(id);
            if (product is null) return NotFound();

            _db.Products.Remove(product);
            await _db.SaveChangesAsync();

            return Content(""); // hx-swap="outerHTML" on the <tr> removes it from the DOM
        }
    }
}
