//using ArronInsurance.Api.Common.ArronInsurance.Api.Common;
//using Microsoft.AspNetCore.Http;

//namespace ArronInsurance.Api.Common
//{
//    public class LegacyUrlMiddleware
//    {
//        private readonly RequestDelegate _next;

//        public LegacyUrlMiddleware(RequestDelegate next)
//        {
//            _next = next;
//        }

//        public async Task InvokeAsync(HttpContext context)
//        {
//            var requestPath = context.Request.Path.Value;

//            if (!string.IsNullOrWhiteSpace(requestPath))
//            {
//                var newUrl = LegacyUrlMapper.GetNewUrl(requestPath);

//                if (!string.IsNullOrWhiteSpace(newUrl))
//                {
//                    context.Response.Redirect(newUrl, permanent: false);
//                    return;
//                }
//            }

//            await _next(context);
//        }
//    }
//}


using Microsoft.AspNetCore.Http;

namespace ArronInsurance.Api.Common
{
    public class LegacyUrlMiddleware
    {
        private readonly RequestDelegate _next;


        public LegacyUrlMiddleware(
            RequestDelegate next)
        {
            _next = next;
        }


        public async Task InvokeAsync(
            HttpContext context)
        {
            var requestPath =
                context.Request.Path.Value;


            if (!string.IsNullOrWhiteSpace(requestPath))
            {
                var newUrl =
                    LegacyUrlMapper.GetNewUrl(
                        requestPath);


                if (!string.IsNullOrWhiteSpace(newUrl))
                {
                    context.Response.Redirect(
                        newUrl,
                        permanent: false);

                    return;
                }
            }


            await _next(context);
        }
    }
}