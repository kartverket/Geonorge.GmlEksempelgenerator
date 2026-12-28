using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Threading;
using System.Web;
using System.Web.Mvc;
using System.Web.Optimization;
using System.Web.Routing;
using Kartverket.GmlSampleGenerator.Helpers;
using Kartverket.GmlSampleGenerator.Models.Translations;

namespace Kartverket.GmlSampleGenerator
{
    public class MvcApplication : System.Web.HttpApplication
    {
        protected void Application_Start()
        {
            AreaRegistration.RegisterAllAreas();
            FilterConfig.RegisterGlobalFilters(GlobalFilters.Filters);
            RouteConfig.RegisterRoutes(RouteTable.Routes);
            BundleConfig.RegisterBundles(BundleTable.Bundles);
        }

        protected void Application_BeginRequest()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;

            if (!IsReturnUrlValid(Context.Request.QueryString))
            {
                Response.StatusCode = 400;
                Response.TrySkipIisCustomErrors = true;
                Response.ContentType = "text/plain";
                Response.Write("Invalid returnUrl");
                Context.ApplicationInstance.CompleteRequest();
                return;
            }

            var cookie = Context.Request.Cookies["_culture"];
            if (cookie == null)
            {
                cookie = new HttpCookie("_culture", Culture.NorwegianCode);
                HttpContext.Current.Response.Cookies.Add(cookie);
            }

            if (!string.IsNullOrEmpty(cookie.Value))
            {
                var culture = new CultureInfo(cookie.Value);
                Thread.CurrentThread.CurrentCulture = culture;
                Thread.CurrentThread.CurrentUICulture = culture;
            }
        }

        bool IsReturnUrlValid(NameValueCollection queryString)
        {
            var returnUrl = queryString?.Get("returnUrl");
            if (string.IsNullOrEmpty(returnUrl))
                return true;

            return ReturnUrlHelper.GetSafeReturnUrl(returnUrl, Request.Url) != null;
        }
    }
}
